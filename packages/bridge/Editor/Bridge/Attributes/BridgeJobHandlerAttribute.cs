using System;

namespace UnityOpenMcpBridge
{
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    public sealed class BridgeJobHandlerAttribute : Attribute
    {
        public string Kind { get; }

        public BridgeJobHandlerAttribute(string kind)
        {
            Kind = kind ?? throw new ArgumentNullException(nameof(kind));
        }
    }
}
