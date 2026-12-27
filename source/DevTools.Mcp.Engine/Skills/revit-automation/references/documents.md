# Revit documents

## Look at a file without opening it

`read_file_info` reads an `.rvt`, `.rfa`, `.rft`, or `.rte` from disk with no Revit running: release
year, worksets, links, project information. `detail: "full"` adds the complete link list. Use it to
choose the Revit year and the worksets before opening a large model.

## Open

| Model | How |
|-------|-----|
| A file, Revit not running | `launch_host` with `filePath`. It picks the year that fits the file |
| A file, Revit running | `open_document` with the full path |
| Revit Server | `open_document` with `RSN://server/model.rvt` |
| Autodesk Docs or Forma | `find_cloud_model`, then `open_document` with the `cloud://` path of the match |

- Open a model in its own year. A newer Revit upgrades it, and the older one cannot read it again.
- `worksets` opens only the user worksets you name, which is much faster for a large model.
  `find_cloud_model` and `read_file_info` list the names. Closed worksets are missing from every
  query, so say which ones were open when you report counts.
- `find_cloud_model` uses the Autodesk account that is signed in to Revit. No match: ask the user to
  sign in, or for the project name. With an empty `project` it lists the projects.
- An `.rvt` that was uploaded as a plain file is not a cloud model and has no path here.
- Read the returned message. It names conflicts with the central model and says how many worksets
  are open.

`open_document` returns a `path`; keep it to open the same model again.

## Close

`close_document` closes the active document and **discards unsaved changes** unless `save` is true.
Check `doc.IsModified` first when the user may have work in it.

## Links

Elements of a link are in another document. `find_elements` takes `{linkInstanceId}@{id}`. In code,
use `RevitLinkInstance.GetLinkDocument()`, which is null while the link is unloaded, and apply
`GetTotalTransform()` to its geometry.
