using DevTools.Mcp.Engine.Code;
using DevTools.Mcp.Engine.Hosts;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.ComponentModel;

namespace DevTools.Mcp.Engine.Tools;

public sealed class CodeModeTool(IHostSessions sessions, CodeModeLimits limits)
{
    public const string Name = "code_mode";

    public static McpServerTool Create(IHostSessions sessions, CodeModeLimits? limits = null) => McpServerTool.Create(
        new CodeModeTool(sessions, limits ?? CodeModeLimits.Default).Run,
        new McpServerToolCreateOptions
        {
            Name = Name,
            Description = Description,
            Destructive = true,
            OpenWorld = true,
        });

    [Description("Run a JavaScript program that searches and calls host tools.")]
    private async Task<CallToolResult> Run(
        [Description("Body of an async function. Not a markdown fence.")] string code,
        [Description("When true, invoke throws unless ReadOnlyHint is true.")] bool readOnly = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var globals = new CodeModeGlobals(sessions, readOnly, cancellationToken);
            var json = await new ScriptRunner(limits).RunAsync(code, globals, cancellationToken).ConfigureAwait(false);
            return CodeModeResult.ToCallToolResult(json);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new CallToolResult
            {
                IsError = true,
                Content = [new TextContentBlock { Text = ex.Message }],
            };
        }
    }

    private const string Description =
        """
        Run a JavaScript program that calls host tools. `code` is the body of an async function, not a markdown fence. `await` works at the top level of the body. `return` is the only value sent back to you. Plain JSON in and out. No Revit or AutoCAD API, no files, no network, no modules.

        Host source for execute_csharp_code or execute_python_code is one string. Take the entry pattern from that tool's description.

        const code = `entry pattern from that tool description`;
        const result = await invoke("execute_csharp_code", { code }, processId);
        return { text: result.content.find(block => block.type === "text")?.text };

        Globals:
        - await search(query, { limit: 8, processId, primitiveType }) returns [{ name, description, processId, primitiveType }]. primitiveType defaults to "tool". Values are "tool", "resource", "resource_template".
        - await describe(name, processId) returns the tool declaration { name, description, inputSchema, annotations }. Call it before invoke when the arguments are not obvious.
        - await invoke(name, args, processId) returns { content, isError }. content holds blocks with type text, image, audio, resource, or resource_link. isError is the host error flag. Pass processId when search shows the same name on more than one host.
        - await read(name, args, processId) returns { contents }, each with uri and text or base64 blob. It throws if name is a tool.
        - return a projected value for JSON text. return an image or audio block, or a read result, when the model must see that block.
        - Text over 40,000 characters keeps the start and end. The full text is saved, and the return includes its path. Image and audio over 1 MiB fail.
        - Limits per run segment: 10 seconds of script time, 5,000,000 statements, 128 MiB memory, recursion depth 100. A syntax or runtime error comes back as an error with its message and line.
        - list_hosts, launch_host, and read_file_info are separate tools. Call them directly.
        - Calls for one processId run one at a time. A later failure does not undo an earlier invoke.
        """;
}
