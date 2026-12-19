# NUnit

Run NUnit tests inside a live Revit or AutoCAD-based host through Microsoft Testing Platform (MTP).

- **Framework:** NUnit, the default engine. The adapter is built against `5.0.0`; other versions run too
- **Adapter:** [`RevitDevTool.TestAdapter`](https://www.nuget.org/packages/RevitDevTool.TestAdapter/0.3.0) `0.3.0`
- **Other frameworks:** [TUnit](/docs/testing/TUnit) and [MSTest](/docs/testing/MSTest) are opt-in

## Project setup

Add the adapter and NUnit to the test project:

```xml title="MyHostTests.csproj"
<PropertyGroup>
  <HostName>Revit</HostName>
  <HostVersion>2025</HostVersion>
</PropertyGroup>

<ItemGroup>
  <PackageReference Include="RevitDevTool.TestAdapter" Version="0.3.0" />
  <PackageReference Include="NUnit" Version="5.0.0" />
  <PackageReference Include="Nice3point.Revit.Toolkit" Version="2025.*" />
</ItemGroup>
```

`HostName` and `HostVersion` are required. For the full list of host names and the optional launch and timeout settings, see [Host settings](/docs/testing/Testing-Overview#host-settings).

:::warning Keep it MTP-only
- The adapter is MTP-native. Do not add `NUnit3TestAdapter`, `Microsoft.Testing.Extensions.VSTestBridge` or a `.runsettings` file.
- Do not set `<RuntimeIdentifier>` on net8 or net10.
- On net48, set `win-x64` only when the SDK needs it for an x64 executable. The package flattens testhost output, so a leftover RID does not nest under `win-x64`.
:::

## Writing tests

Use normal NUnit attributes such as `[TestFixture]`, `[Test]`, `[SetUp]` and parameterized cases. Tests run in host context, so document access, transactions, selection and UI-thread rules still apply.

```csharp title="HostTests.cs"
using Nice3point.Revit.Toolkit;

[TestFixture]
public sealed class HostTests
{
    [Test]
    public void Revit_application_is_available()
    {
        Assert.That(RevitContext.Application, Is.Not.Null);
    }
}
```

:::tip Use Nice3point.Revit.Toolkit
It brings the Revit API references and `RevitContext` (`Application`, `UiApplication`, `ActiveDocument`, `ActiveView`), and it works well with .NET Revit test projects. See [RevitToolkit](https://github.com/Nice3point/RevitToolkit).
:::

## Running

```powershell title="Terminal"
dotnet run --project .\MyHostTests.csproj -c Debug -- --filter Revit_application
```

- Options after `--` go to Microsoft Testing Platform. The package already passes `--output Detailed`.
- Host test projects run one after another, because a second runner meets a busy host. `dotnet test` also works once `global.json` has `"test": { "runner": "Microsoft.Testing.Platform" }`.
- `--filter` takes a method name or a substring of one.
- `--list-tests` shows the discovered tests.
- Set `<ForceLaunch>true</ForceLaunch>` in the project when you need a fresh host.

## Debugging and troubleshooting

Attach Visual Studio, Rider or C# Dev Kit to the Autodesk host process before running a test when you need to debug host API code. See [Attach Debugger](/docs/execution/python/Execution-PythonDebugging).

| Symptom | Check |
| --- | --- |
| Zero tests discovered | MTP packages and NUnit references are present; no VSTest adapters |
| Host does not start | `HostName`, `HostVersion`, installation path and `LaunchTimeout` |
| `The host did not start the run` | A modal dialog is open in the host; close it and run again |
| `The host sent nothing for` *n* `s` | A test or fixture setup ran longer than `PerTestTimeout`; raise it or check document state |
| `Host testing session is busy.` | Another test run is still using that host; wait for it, or pick another host with `--pid` |
| API call fails | The test runs inside the expected host and target framework |

See [Testing Overview](/docs/testing/Testing-Overview) for the shared pipe and lifecycle model.
