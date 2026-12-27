# Revit API documentation

The `rvtdocs-mcp` server, when the client has it, searches rvtdocs.com. Without it, use the site.

| Need | Call |
|------|------|
| Find the API for a task | `rvtdocs_search(query="structural rebar placement", year="2026", limit=15)` |
| List a namespace or class | `rvtdocs_scan(target="Autodesk.Revit.DB.Structure", types="class")` |
| What changed between years | `rvtdocs_diff(from_year="2024", to_year="2027", scope="Autodesk.Revit.DB.Electrical")` |
| Signatures and remarks of one member | `rvtdocs_fetch(url="https://rvtdocs.com/2026/Autodesk.Revit.DB.Wall.Create")` |

Search first, and fetch a page only when you need its signatures. Repository code that differs by year uses
`#if REVIT2025_OR_GREATER`.

Packages that work well for geometry and data in a host: `Clipper2` (polygon boolean and offset), `NetTopologySuite` (2D
spatial operations), `MathNet.Numerics` (linear algebra), `CsvHelper`, `MiniExcel`.
