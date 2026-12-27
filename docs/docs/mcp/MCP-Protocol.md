# Protocol

The Model Context Protocol (MCP) is a standard way for an AI client to discover and use capabilities exposed by a server. RevitDevTool uses the protocol to connect an AI client to running Revit or AutoCAD-family hosts.

<LogoRow items={['mcp', 'cursor', 'claude', 'copilot', 'codex']} />

:::tip Any MCP 2.0 client
Any client that supports MCP 2.0 can connect. Read the [latest protocol specification](https://modelcontextprotocol.io/specification/2026-07-28).
:::

## Official SDKs

RevitDevTool pins the SDK versions used by its two toolset entry points:

| SDK | Pinned version | Official documentation |
| --- | --- | --- |
| .NET SDK | `2.5.0` | [C# SDK Getting Started](https://github.com/modelcontextprotocol/csharp-sdk/blob/main/docs/concepts/getting-started.md) · [C# SDK repository](https://github.com/modelcontextprotocol/csharp-sdk) |
| Python SDK | `2.4.0` | [Python SDK documentation](https://github.com/modelcontextprotocol/python-sdk/blob/main/docs/index.md) · [Python SDK repository](https://github.com/modelcontextprotocol/python-sdk) |

For the protocol itself, see the [official MCP specification](https://modelcontextprotocol.io/specification/2026-07-28).

## Core concepts

| MCP concept | Meaning |
| --- | --- |
| Client | The AI application, such as Cursor, Claude, GitHub Copilot or Codex |
| Server | The local RevitDevTool MCP service that connects the client to hosts |
| Tool | An operation the client can call, such as querying a model or opening a document |
| Resource | Readable context identified by a URI, such as model state |
| Skill | Instructions that the client loads when a task needs them |

The normal user-facing flow is: connect the client, list running hosts, then write one `code_mode` program that searches the host's capabilities, calls the best match, and returns only the result you need.

<SequenceFlow
  participants={[
    { id: 'client', title: 'AI client', subtitle: 'Cursor, Claude, Copilot, Codex' },
    { id: 'server', title: 'MCP server', subtitle: 'DevTools.Mcp' },
    { id: 'host', title: 'Revit / AutoCAD', subtitle: 'RevitDevTool' },
  ]}
  steps={[
    { from: 'client', to: 'server', text: 'list_hosts', detail: 'The assistant asks which hosts are running' },
    { from: 'server', to: 'client', text: 'Running hosts', back: true, detail: 'The server lists the Revit and AutoCAD sessions it found' },
    { from: 'client', to: 'server', text: 'code_mode', detail: 'The assistant sends one short program: search, call, return' },
    { from: 'server', to: 'host', text: 'Find and run the capability', detail: 'The server finds the matching capability and runs it in the host' },
    { from: 'host', to: 'server', text: 'Result', back: true, detail: 'The host returns the result of the call' },
    { from: 'server', to: 'client', text: 'Only what your program returns', back: true, detail: 'Only the values the program returns go back to the assistant' },
  ]}
/>

## The MCP view

The **MCP** toggle in the panel shows a list of every tool the host can offer: the built-in ones and those from the .NET and Python toolsets you load. It shows how many tools each source provides, how often each was called, and lets you search by name.

![MCP view listing built-in, .NET and Python tools](/images/features/Feature_MCP.png)

Use **Load .NET Toolset** and **Load Python Toolset** at the bottom to add a toolset.

:::info Settings only lists and removes sources
Toolsets are added from the **MCP** view. **Settings → MCP** lists the sources you have loaded under **Custom Loaded Sources** and lets you remove them.

![MCP settings listing custom loaded sources](/images/settings/Settings_MCP.png)
:::

## Tools your client sees

The MCP service exposes a small, fixed tool list:

| Tool | Purpose |
| --- | --- |
| `list_hosts` | Show running Revit and AutoCAD-family hosts and whether each is connected |
| `launch_host` | Start a supported host, and open a model in it when you give `filePath`. It returns when the model is open |
| `read_file_info` | Read metadata and a safe summary for a local file |
| `code_mode` | Run a short JavaScript program that searches, describes, invokes, and reads host capabilities |

The list does not change when you register toolsets. Host and toolset capabilities are reached from inside `code_mode`, not added to the client's tool list.

## Host capabilities

`code_mode` searches the catalog of the selected host. Typical built-in capabilities are:

| Capability | Purpose |
| --- | --- |
| `execute_csharp_code` | Run C# code in the host context |
| `execute_python_code` | Run Python code in the host context |
| `run_command` | Run a command of your compiled `.dll` or a script of your folder, and add it to the Command Execution tree of the panel. `add` on a path that is already there reads it again |
| `add_tools` | Add, reload, remove, or list your own MCP toolsets |
| `open_document` | Open a model or drawing in the host; see [Open models and drawings](#open-models-and-drawings) |
| `find_cloud_model` | Revit: find Autodesk Docs cloud models by project and model name, with the account signed in to Revit, and get the path and worksets for `open_document` |
| `close_document` | Close the active document in the host and return the path that opens it again. Unsaved changes are discarded unless `save` is true |
| `navigate_history` | Move backward or forward through supported model changes |
| `view_screenshot` | Capture the current host view for visual inspection |

Specialized capabilities and registered toolsets are preferred over the code-execution fallbacks. Pass `readOnly: true` to `code_mode` to block any capability that is not marked read-only. The exact entries depend on which host is running and which toolsets are registered.

## Open models and drawings

`open_document`, and `launch_host` with `filePath`, take these paths:

| Host | Path | Good to know |
| --- | --- | --- |
| Revit | A local or network file | |
| Revit | `RSN://server/model.rvt` | A Revit Server model |
| Revit | `cloud://{region}/{projectGuid}/{modelGuid}` | A cloud model in Autodesk Docs. `find_cloud_model` returns this path; sign in to Revit first. For `launch_host`, also give `hostApp` and `versionNumber` |
| AutoCAD family | A `.dwg`, `.dxf`, or `.dwt` file | `readOnly` opens it read-only. The reply names xrefs whose file is missing |
| Civil 3D 2024 and later | A drawing | The reply also names the data shortcut project, and data references whose source is missing or newer |
| Plant 3D 2024 and later | The `Project.xml` of a project | Makes the project current and lists its drawings. Drawings of a cloud project open read-only. For `launch_host`, also give `hostApp` |

In Revit, `worksets` opens only the user worksets that you name. Revit dialogs that would block the call, such as unresolved references, are answered without saving or overwriting, and the host log names each one.

Cloud models, Revit Server models, and Plant 3D projects need the add-in `4.0.0-beta.11` or later. To open them with `launch_host`, you also need the Daemon `4.0.0-beta.10` or later.

## Default resources

RevitDevTool provides context resources for the connected host:

| Host | Resource URI | Purpose |
| --- | --- | --- |
| Revit | `revit://model/context` | Host version, units, levels, phases, active view, links, and element counts of the current model |
| Revit | `revit://model/warnings` | Current model warnings |

These resources are read-only context. Registered .NET or Python toolsets may add additional tools and resources for their own domain.

## Skills

The server ships agent skills. A client that supports the MCP Skills extension lists them and loads one when the task needs it:

| Skill | Use |
| --- | --- |
| `revit-automation` | Query, change, check, and undo work in a live Revit model |
| `autocad-automation` | The same for AutoCAD, Civil 3D, and Plant 3D |
| `addin-development` | Run, test, and debug your own add-ins, scripts, and toolsets, and read logs after a crash |

The skills need the Daemon `4.0.0-beta.10` or later. There is nothing else to install, and they update with the server. Clients without skill support still get full tool descriptions.

## .NET and Python toolsets

RevitDevTool accepts both compiled .NET assemblies and Python toolset folders containing a `*mcp.py` entry file. The entry file carries its own PEP 723 dependency metadata; its capabilities appear alongside the defaults when the relevant host is running.

Use [MCP .NET](/docs/mcp/MCP-CSharp) or [MCP Python](/docs/mcp/MCP-Python) for registration guidance.
