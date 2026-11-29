using System;

namespace UnityOpenMcpBridge
{
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    public sealed class BridgePromptAttribute : Attribute
    {
        public string Name { get; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string Role { get; set; } = "user";
        public bool Enabled { get; set; } = true;

        public BridgePromptAttribute(string name)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
        }
    }
}
