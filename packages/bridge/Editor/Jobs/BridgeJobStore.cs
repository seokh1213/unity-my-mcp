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

        private static string JobsDirectory => Path.Combine(
            BridgeSession.ProjectPath, "Library", "UnityOpenMcp", "Jobs");

        internal static BridgeJobRecord Enqueue(
            string kind, string payloadJson, string title)
        {
            if (string.IsNullOrWhiteSpace(kind))
                throw new ArgumentException("Job kind is required.", nameof(kind));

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
            };
            Save(record);
            return record;
        }

        internal static BridgeJobRecord Get(string jobId)
        {
            if (!IsValidId(jobId)) return null;
            lock (Sync)
            {
                return Read(PathFor(jobId));
            }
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
            return List(null, 200)
                .Where(record => record.status == BridgeJobStatus.Queued
                    || record.status == BridgeJobStatus.Running)
                .Where(record => ParseUtc(record.nextRunAt) <= now)
                .OrderBy(record => record.createdAt, StringComparer.Ordinal)
                .FirstOrDefault();
        }

        internal static void MarkRunning(BridgeJobRecord record)
        {
            record.status = BridgeJobStatus.Running;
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
            if (!IsValidId(jobId)) return;
            lock (Sync)
            {
                var path = PathFor(jobId);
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
                if (File.Exists(path)) File.Delete(path);
                File.Move(temporary, path);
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

        private static bool IsValidId(string jobId)
        {
            return Guid.TryParseExact(jobId, "N", out _);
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
