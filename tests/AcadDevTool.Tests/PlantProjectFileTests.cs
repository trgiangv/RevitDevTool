using AcadDevTool.Core.Plant3D;

namespace AcadDevTool.Tests;

[TestClass]
public sealed class PlantProjectFileTests
{
    private readonly string _folder = Directory.CreateTempSubdirectory("plant-project-").FullName;

    [TestCleanup]
    public void Delete() => Directory.Delete(_folder, recursive: true);

    [TestMethod]
    [DataRow("", false)]
    [DataRow("<DocumentServer Name=\"Default\" />", false)]
    [DataRow("<DocumentServer Name=\"Cloud\" Url=\"DocumentServer.slnk\" />", true)]
    [DataRow("<DocumentServer Name=\"Vault\" />", true)]
    public void Document_server_tells_a_cloud_project(string server, bool expected) =>
        Assert.AreEqual(expected, PlantProjectFile.Read(Write($"<Project><ProjectVersion>92</ProjectVersion><ProjectParts />{server}</Project>"))!.IsCloud);

    [TestMethod]
    [DataRow("<ProjectVersion>91</ProjectVersion>", "91")]
    [DataRow("", "0")]
    public void Version_is_read(string version, string expected) =>
        Assert.AreEqual(expected, PlantProjectFile.Read(Write($"<Project>{version}<ProjectParts /></Project>"))!.Version);

    [TestMethod]
    [DataRow("<Project />")]
    [DataRow("not xml")]
    public void Other_xml_is_not_a_project(string content) => Assert.IsNull(PlantProjectFile.Read(Write(content)));

    [TestMethod]
    public void Drawing_belongs_to_the_project_above_it()
    {
        var file = Write("<Project><ProjectParts /></Project>");
        Assert.AreEqual(file, PlantProjectFile.OwnerOf(Path.Combine(_folder, "Orthos", "DWGs", "a.dwg"))!.Path);
    }

    private string Write(string content)
    {
        var file = Path.Combine(_folder, "Project.xml");
        File.WriteAllText(file, content);
        return file;
    }
}
