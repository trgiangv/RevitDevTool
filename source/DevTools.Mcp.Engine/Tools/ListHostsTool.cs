using DevTools.Mcp.Engine.Contracts;
using DevTools.Mcp.Engine.Hosts;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;

namespace DevTools.Mcp.Engine.Tools;

public sealed class ListHostsTool(IHostSessions sessions)
{
    public const string Name = "list_hosts";

    public static McpServerTool Create(IHostSessions sessions) => McpServerTool.Create(
        new ListHostsTool(sessions).List,
        new McpServerToolCreateOptions
        {
            Name = Name,
            Description =
                "List running hosts. " +
                "Returns hostApp, processId, version, and connected for each host.",
            ReadOnly = true,
            Destructive = false,
            OpenWorld = false,
        });

    [Description("List running hosts.")]
    public CallToolResult List() => ToolResults.Result(new HostList(sessions.List()), structured: true);
}
