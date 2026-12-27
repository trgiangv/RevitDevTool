# Tests that run in the host

Test bodies run inside Revit or an AutoCAD-family host with the real document and API. You run them
from a terminal in the test project, not through MCP. The runner reuses a running host of the right year
or starts one.

## .NET

NUnit by default. For TUnit or MSTest, set `<TestingFramework>` to `tunit` or `mstest` and reference
that framework.

```xml
<PropertyGroup>
  <HostName>Revit</HostName>
  <HostVersion>2026</HostVersion>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="RevitDevTool.TestAdapter" Version="0.4.0" />
  <PackageReference Include="NUnit" Version="5.0.0" />
</ItemGroup>
```

Add the Autodesk API reference for that year. Do not add `NUnit3TestAdapter` or another test adapter.

```powershell
dotnet run --project MyTests.csproj -- --list-tests
dotnet run --project MyTests.csproj -- --filter Creates_wall
dotnet run --project MyTests.csproj -- --pid 12345 --filter Creates_wall
```

`--filter` takes a method name. `FullyQualifiedName~` matches nothing, and exit code 8 means no test
matched. `--pid` picks one running host from `list_hosts`.

## Python

```powershell
uv add revitdevtool_pytest
uv run pytest --host revit --host-version 2026 -v
```

The entry object is `__revit__` (the `UIApplication`) in Revit. Import the host API inside the test
or fixture, not at the top of the file: the file is also collected outside the host.

```python
import pytest

@pytest.fixture
def doc():
    return __revit__.ActiveUIDocument.Document

def test_has_levels(doc):
    from Autodesk.Revit.DB import FilteredElementCollector, Level
    assert FilteredElementCollector(doc).OfClass(Level).GetElementCount() > 0
```

- Packages the tests need go in a `# /// script` header in `conftest.py`.
- `test_*_ipy.py` runs in IronPython: `unittest.TestCase` only, with no fixtures and no packages.

## Host names

| Product | .NET `HostName` | pytest `--host` |
|---------|-----------------|-----------------|
| Revit | `Revit` | `revit` |
| AutoCAD | `AutoCad` | `autocad` |
| Civil 3D | `Civil3D` | `civil3d` |
| Plant 3D | `Plant3D` | `plant3d` |
| Architecture, Mechanical, Electrical, MEP, Map 3D | `AcadArch`, `AcadMech`, `AcadElec`, `AcadMep`, `AcadMap3D` | the same in lower case |

## Rules

- One run at a time for each host. A second one stops with `Host testing session is busy.`
- Leave the document as you found it: roll the transaction back, or delete what the test made.
- `The host did not start the run` means that a dialog is open in the host.
- A long test needs a larger `PerTestTimeout` (`--per-test-timeout` in pytest). The default is 60 seconds.
