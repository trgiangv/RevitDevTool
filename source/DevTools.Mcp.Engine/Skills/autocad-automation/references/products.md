# Civil 3D and Plant 3D

## Civil 3D

`CivilApplication.ActiveDocument`, in `Autodesk.Civil.ApplicationServices`, is the start of the object
model. It returns object IDs; open them with a normal AutoCAD transaction.

| Objects | From the civil document |
|---------|-------------------------|
| Surfaces | `GetSurfaceIds()` |
| Alignments | `GetAlignmentIds()`, then `GetProfileIds()` on each |
| Pipe networks | `GetPipeNetworkIds()` |
| Corridors | `CorridorCollection` |

C# needs no extra reference. Python loads the assembly first:

```python
import clr
clr.AddReference("AeccDbMgd")
from Autodesk.Civil.ApplicationServices import CivilApplication

def run():
    civil = CivilApplication.ActiveDocument
    print(civil.GetAlignmentIds().Count, "alignments,", civil.GetSurfaceIds().Count, "surfaces")

run()
```

- An object may be a data reference from another drawing. `open_document` names the references whose
  source is missing or newer. Do not report geometry from those as current, and do not edit any reference:
  change it in its source drawing.
- Synchronizing references and changing the working folder is the user's step, in Toolspace.

## Plant 3D

Work with a project, not with single drawings. Plant data belongs to the project that is current.

1. `open_document` with the full path of the project's `Project.xml`. The result lists the drawings by
   part: `PnId`, `Piping`, `Iso`, `Ortho`. `notOnDisk` lists drawings with no local file.
2. `open_document` with one of those paths.
3. In code, `PlantApplication.CurrentProject`, in `Autodesk.ProcessPower.PlantInstance`, is the project, and
   its `ProjectParts` hold the drawings and the data links.

| Case | Do |
|------|----|
| Drawings of the current project are open and another project is needed | Close them first |
| Drawing of a cloud project | It opens with `readOnly: true` while its project is current. To edit, the user opens it in Project Manager, which checks it out |
| The project was made by an older version | The user migrates it in Project Manager. Older versions cannot open it afterwards |
| Plant 3D 2022 or 2023 | The user opens the project in Project Manager |

Change tags and properties through the project's data links, not by editing the drawing objects: the
project database and the drawing must agree.
