# Sample files

## Revit

Path: `C:\Program Files\Autodesk\Revit {Version}\Samples\`, present in 2022–2027 installs.

| File | Size | Use |
|------|------|-----|
| `Snowdon Towers Sample Architectural.rvt` | 97 MB | Large multi-story model (perf, query, CRUD) |
| `Snowdon Towers Sample Structural.rvt` | 28 MB | Beams, columns, foundations |
| `Snowdon Towers Sample HVAC.rvt` | 22 MB | Ducts, fittings |
| `Snowdon Towers Sample Electrical.rvt` | 40 MB | Circuits, panels |
| `Snowdon Towers Sample Plumbing.rvt` | 42 MB | Pipe systems |
| `Snowdon Towers Sample Facades.rvt` | 53 MB | Curtain walls, panels |
| `Snowdon Towers Sample Site.rvt` | 54 MB | Site and topo |
| `BIM_Projekt_Golden_Nugget-Architektur_und_Ingenieurbau.rvt` | 138 MB | Complex mixed use (stress test) |
| `rac_basic_sample_family.rfa` | 0.4 MB | Family editing |

## AutoCAD family

Base samples, present with any AutoCAD-family product, under
`C:\Program Files\Autodesk\AutoCAD {Version}\Sample\`:

| Subfolder | Files | Use |
|-----------|-------|-----|
| `en-us\DesignCenter\` | `Home - Space Planner.dwg`, `House Designer.dwg`, `HVAC*.dwg`, `Kitchens.dwg`, `Landscaping.dwg`, … | 2D layout, block references, layers |
| `en-us\Dynamic Blocks\` | `Architectural - Imperial.dwg`, `Civil - Imperial.dwg`, … | Dynamic blocks, visibility states |
| `Sheet Sets\Architectural\` | `A-01.dwg` to `A-05.dwg`, `Res\*.dwg` | Sheet sets, viewports, details |
| `Sheet Sets\Civil\` | Civil drawings | Plan and profile sheets |
| `Sheet Sets\Manufacturing\` | Mechanical drawings | Manufacturing drawings |
| `Mechanical Sample\` | `Mechanical - Xref.dwg`, `Data Extraction*.dwg`, … | Xrefs, data extraction, tables |
| `Database Connectivity\` | `Floor Plan Sample.dwg` | Database-linked objects |

Civil 3D, only when installed, under `C:\Program Files\Autodesk\AutoCAD {Version}\C3D\Help\Civil Tutorials\Drawings\`:

| Pattern | Count | Use |
|---------|-------|-----|
| `Align-*.dwg` | 15+ | Horizontal alignments |
| `Assembly-*.dwg` | 5+ | Corridor assemblies |
| `Corridor-*.dwg` | 5+ | Corridor modeling |
| `Grading-*.dwg` | 5+ | Grading and earthwork |
| `Profile-*.dwg` | 5+ | Vertical profiles |
| `Surface-*.dwg` | 5+ | TIN surfaces |
| `Pipe-*.dwg` | 5+ | Pipe networks |

Other vertical products have their own subfolder under the AutoCAD install:
`C3D\` (Civil 3D), `PLNT3D\` (Plant 3D, P&ID and 3D piping, may not be
installed), `ACA\` (Architecture, may be empty), `Map\` (Map 3D GIS samples
under `Map\Sample\`, usually bundled with Civil 3D). When a product folder is
missing, use the base `Sample\` folder.
