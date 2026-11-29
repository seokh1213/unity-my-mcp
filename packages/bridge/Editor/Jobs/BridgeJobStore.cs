using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace UnityOpenMcpBridge
{
    internal static class BridgeJobStore
    {
        private static readonly object Sync = new();
        private static readonly HashSet<string> WarnedUnreadableRecords = new();
        private static DateTime _lastPruneUtc = DateTime.MinValue;

        private const int MaxRetainedRecords = 500;
        private static readonly TimeSpan TerminalRetention = TimeSpan.FromMinutes(30);

        private static string JobsDirectory => Path.Combine(
            BridgeSession.ProjectPath, "Library", "UnityOpenMcp", "Jobs");

        internal static BridgeJobRecord Enqueue(
            string kind, string payloadJson, string title)
        {
            if (string.IsNullOrWhiteSpace(kind))
                throw new ArgumentException("Job kind is required.", nameof(kind));
            BridgeJobRegistry.EnsureScanned();
            if (!BridgeJobRegistry.TryGet(kind, out _))
                throw new ArgumentException(
                    $"No [BridgeJobHandler] is registered for kind '{kind}'.", nameof(kind));

            var now = UtcNow();
            var record = new BridgeJobRecord
            {
                id = Guid.NewGuid().ToString("N"),
                kind = kind,
                title = string.IsNullOrWhiteSpace(title) ? kind : title,
                status = BridgeJobStatus.Queued,
                progress = 0f,
                message = "Queued",
                payloadJson = payloadJson,
                createdAt = now,
                updatedAt = now,
                nextRunAt = now,
                domainId = AppDomain.CurrentDomain.Id,
            };
            Save(record);
            return record;
        }

        internal static BridgeJobRecord Get(string jobId)
        {
            if (!TryNormalizeId(jobId, out var normalized)) return null;
            lock (Sync)
            {
                return Read(PathFor(normalized));
            }
        }

        internal static bool Exists(string jobId)
        {
            return Get(jobId) != null;
        }

        internal static List<BridgeJobRecord> List(string status, int maxResults)
        {
            if (maxResults <= 0) maxResults = 50;
            maxResults = Math.Min(maxResults, 200);
            lock (Sync)
            {
                if (!Directory.Exists(JobsDirectory)) return new List<BridgeJobRecord>();
                return Directory.GetFiles(JobsDirectory, "*.json")
                    .Select(Read)
                    .Where(record => record != null)
                    .Where(record => string.IsNullOrEmpty(status) || record.status == status)
                    .OrderByDescending(record => record.createdAt, StringComparer.Ordinal)
                    .Take(maxResults)
                    .ToList();
            }
        }

        internal static BridgeJobRecord NextRunnable()
        {
            var now = DateTime.UtcNow;
            lock (Sync)
            {
                if (!Directory.Exists(JobsDirectory)) return null;
                BridgeJobRecord best = null;
                var bestDue = DateTime.MaxValue;
                // Scan every record and order by due time. Ordering a capped
                // createdAt window would silently starve queued jobs once the
                // directory passed the cap.
                foreach (var path in Directory.GetFiles(JobsDirectory, "*.json"))
                {
                    var record = Read(path);
                    if (record == null) continue;
                    if (record.status != BridgeJobStatus.Queued
                        && record.status != BridgeJobStatus.Running) continue;
                    var due = ParseUtc(record.nextRunAt);
                    if (due > now) continue;
                    if (best == null || due < bestDue
                        || (due == bestDue
                            && string.CompareOrdinal(record.createdAt, best.createdAt) < 0))
                    {
                        best = record;
                        bestDue = due;
                    }
                }
                return best;
            }
        }

        internal static void MarkRunning(BridgeJobRecord record)
        {
            record.status = BridgeJobStatus.Running;
            record.attempts++;
            // A step that never reaches Apply (the handler triggered a domain
            // reload) resumes here in a new domain. Counting those resumes is
            // what catches a restart loop without failing a long job that
            // legitimately ticks thousands of times in one domain.
            var domain = AppDomain.CurrentDomain.Id;
            if (record.domainId != domain)
            {
                record.domainId = domain;
                record.restarts++;
            }
            record.message = string.IsNullOrEmpty(record.message)
                ? "Running"
                : record.message;
            Touch(record);
            Save(record);
        }

        internal static void Apply(BridgeJobRecord record, BridgeJobStepResult result)
        {
            if (result == null)
                result = BridgeJobStepResult.Fail("Job handler returned null.");
            record.status = result.Status;
            record.progress = Mathf.Clamp01(result.Progress);
            if (result.StateJson != null) record.stateJson = result.StateJson;
            if (result.ResultJson != null) record.resultJson = result.ResultJson;
            if (result.Message != null) record.message = result.Message;
            record.nextRunAt = DateTime.UtcNow
                .AddSeconds(result.DelaySeconds)
                .ToString("o", CultureInfo.InvariantCulture);
            Touch(record);
            Save(record);
        }

        internal static bool Cancel(string jobId)
        {
            var record = Get(jobId);
            if (record == null || IsTerminal(record.status)) return false;
            record.status = BridgeJobStatus.Cancelled;
            record.message = "Cancelled";
            Touch(record);
            Save(record);
            return true;
        }

        internal static string ToJson(BridgeJobRecord record)
        {
            return record == null ? "null" : JsonUtility.ToJson(record);
        }

        internal static void DeleteForTests(string jobId)
        {
            if (!TryNormalizeId(jobId, out var normalized)) return;
            lock (Sync)
            {
                var path = PathFor(normalized);
                if (File.Exists(path)) File.Delete(path);
            }
        }

        private static void Save(BridgeJobRecord record)
        {
            lock (Sync)
            {
                Directory.CreateDirectory(JobsDirectory);
                var path = PathFor(record.id);
                var temporary = path + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(record, true));
                // Replace, not delete-then-move: a crash in that window loses
                // the record entirely and the job silently disappears.
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                PruneLocked();
            }
        }

        // Terminal records have no reader once the caller fetched them, and the
        // runner re-reads every file on each tick, so keep the directory small.
        private static void PruneLocked()
        {
            var now = DateTime.UtcNow;
            if ((now - _lastPruneUtc) < TimeSpan.FromSeconds(60)) return;
            _lastPruneUtc = now;

            var files = Directory.GetFiles(JobsDirectory, "*.json");
            var terminal = new List<(DateTime updated, string path)>();
            foreach (var path in files)
            {
                var record = Read(path);
                if (record == null)
                {
                    // Save writes to a .tmp and replaces it atomically, so an
                    // unreadable *.json is a transient read failure (another
                    // process holding the file) or external corruption, not a
                    // torn write. Never delete it: this is the record's only
                    // copy and dropping it loses the job silently.
                    if (WarnedUnreadableRecords.Add(path))
                        Debug.LogWarning(
                            $"[Unity Open MCP Bridge] Unreadable job record left in place: '{path}'.");
                    continue;
                }
                if (!IsTerminal(record.status)) continue;
                var updated = ParseUtc(record.updatedAt);
                if (now - updated > TerminalRetention)
                {
                    try { File.Delete(path); } catch { }
                    continue;
                }
                terminal.Add((updated, path));
            }

            var remaining = Directory.GetFiles(JobsDirectory, "*.json").Length;
            if (remaining <= MaxRetainedRecords) return;
            terminal.Sort((left, right) => left.updated.CompareTo(right.updated));
            foreach (var entry in terminal)
            {
                if (remaining <= MaxRetainedRecords) break;
                try
                {
                    File.Delete(entry.path);
                    remaining--;
                }
                catch { }
            }
        }

        private static BridgeJobRecord Read(string path)
        {
            try
            {
                return JsonUtility.FromJson<BridgeJobRecord>(File.ReadAllText(path));
            }
            catch
            {
                return null;
            }
        }

        private static string PathFor(string jobId)
        {
            return Path.Combine(JobsDirectory, jobId + ".json");
        }

        private static bool TryNormalizeId(string jobId, out string normalized)
        {
            normalized = null;
            if (string.IsNullOrWhiteSpace(jobId)) return false;
            // Both forms are valid GUID text; the store keys on the undashed
            // form, and callers obtain dashed ids from project-command jobs.
            if (!Guid.TryParse(jobId.Trim(), out var parsed)) return false;
            normalized = parsed.ToString("N");
            return true;
        }

        private static bool IsTerminal(string status)
        {
            return status == BridgeJobStatus.Completed
                || status == BridgeJobStatus.Failed
                || status == BridgeJobStatus.Cancelled;
        }

        private static void Touch(BridgeJobRecord record)
        {
            record.updatedAt = UtcNow();
        }

        private static string UtcNow()
        {
            return DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        }

        private static DateTime ParseUtc(string value)
        {
            return DateTime.TryParse(
                value, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var parsed)
                ? parsed
                : DateTime.MinValue;
        }
    }
}
