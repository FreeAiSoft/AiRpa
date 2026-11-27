using System;
using System.Collections.Generic;
using System.Linq;
using Agent.Core.Models;
using RPA.Shared.Models;

namespace RPA.Shared.AgentTools
{
    /// <summary>Registry of agent tools with per-mode filtering.</summary>
    public sealed class AgentToolRegistry
    {
        private readonly Dictionary<string, IAgentTool> _tools =
            new Dictionary<string, IAgentTool>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _disabled =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public void Register(IAgentTool tool)
        {
            if (tool == null) throw new ArgumentNullException(nameof(tool));
            _tools[tool.Name] = tool;
        }

        /// <summary>Marks a tool disabled so it is hidden from the model and never invoked.</summary>
        public void Disable(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            _disabled.Add(name.Trim());
        }

        public IAgentTool Find(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            IAgentTool tool;
            return _tools.TryGetValue(name.Trim(), out tool) ? tool : null;
        }

        /// <summary>Tools allowed in the given mode: Act gets everything, Plan gets read-only only.</summary>
        public IReadOnlyList<IAgentTool> ForMode(AgentMode mode)
        {
            return ForMode(mode, AgentPermissions.All);
        }

        /// <summary>Tools allowed for a mode AND whose permission category is enabled.</summary>
        public IReadOnlyList<IAgentTool> ForMode(AgentMode mode, AgentPermissions allowed)
        {
            return ForMode(mode, allowed, WorkflowWriteWay.All);
        }

        /// <summary>Tools allowed for a mode, enabled permission category and enabled writing way.</summary>
        public IReadOnlyList<IAgentTool> ForMode(AgentMode mode, AgentPermissions allowed, WorkflowWriteWay allowedWays)
        {
            // Help is a pure support chat: it answers from the bundled documentation and exposes no tools.
            if (mode == AgentMode.Help)
                return new List<IAgentTool>();

            return _tools.Values
                .Where(t => !_disabled.Contains(t.Name)
                         && (mode == AgentMode.Act || !t.Mutates)
                         && (allowed & t.Permission) != 0
                         && (t.Way == WorkflowWriteWay.None || (allowedWays & t.Way) != 0))
                .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
