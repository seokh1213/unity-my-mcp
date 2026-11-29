using System;
using System.ComponentModel;
using System.Reflection;

namespace UnityOpenMcpBridge
{
    public sealed class BridgePromptEntry
    {
        private object _instance;

        public string Name { get; }
        public string Title { get; }
        public string Description { get; }
        public string Role { get; }
        public MethodInfo Method { get; }
        public ParameterInfo[] Parameters { get; }
        public Type DeclaringType { get; }

        public BridgePromptEntry(BridgePromptAttribute attribute, MethodInfo method)
        {
            Name = attribute.Name;
            Title = attribute.Title;
            Description = attribute.Description
                ?? method.GetCustomAttribute<DescriptionAttribute>()?.Description;
            Role = attribute.Role == "assistant" ? "assistant" : "user";
            Method = method;
            Parameters = method.GetParameters();
            DeclaringType = method.DeclaringType;
        }

        public object GetInstance()
        {
            if (Method.IsStatic) return null;
            if (_instance == null)
                _instance = Activator.CreateInstance(DeclaringType);
            return _instance;
        }
    }
}
