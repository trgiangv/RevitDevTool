using AcadDevTool.Core.Civil3D;

namespace AcadDevTool.Tests;

[TestClass]
public sealed class CivilProjectFolderTests
{
    private readonly string _folder = Directory.CreateTempSubdirectory("civil-project-").FullName;

    [TestCleanup]
    public void Delete() => Directory.Delete(_folder, recursive: true);

    [TestMethod]
    public void Drawing_belongs_to_the_project_above_it()
    {
        Write("<History><ShortProjectID uuid=\"Demo-1\" desc=\"\"/></History>");

        var project = CivilProjectFolder.OwnerOf(Path.Combine(_folder, "Production Drawings", "a.dwg"));

        Assert.AreEqual(new CivilProjectFolder(_folder, "Demo-1"), project);
    }

    [TestMethod]
    [DataRow("<History/>")]
    [DataRow("not xml")]
    public void History_without_an_id_is_not_a_project(string content)
    {
        Write(content);

        Assert.IsNull(CivilProjectFolder.Read(_folder));
    }

    private void Write(string content)
    {
        var shortcuts = Directory.CreateDirectory(Path.Combine(_folder, "_Shortcuts")).FullName;
        File.WriteAllText(Path.Combine(shortcuts, "ShortcutsHistory.xml"), content);
    }
}
