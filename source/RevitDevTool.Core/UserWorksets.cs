namespace RevitDevTool.Core;

public static class UserWorksets
{
    public static IReadOnlyList<string> Names(ModelPath path) =>
        [.. WorksharingUtils.GetUserWorksetInfo(path).Select(workset => workset.Name)];

    public static WorksetConfiguration OpenOnly(ModelPath path, IReadOnlyCollection<string> names)
    {
        var worksets = WorksharingUtils.GetUserWorksetInfo(path);
        var missing = names.Except(worksets.Select(workset => workset.Name)).ToList();
        if (missing.Count > 0)
        {
            throw new ArgumentException(
                $"No workset named {Quote(missing)}. The model has {Quote(worksets.Select(workset => workset.Name))}.");
        }

        var configuration = new WorksetConfiguration(WorksetConfigurationOption.CloseAllWorksets);
        configuration.Open([.. worksets
            .Where(workset => names.Contains(workset.Name))
            .Select(workset => workset.Id)]);
        return configuration;
    }

    public static string Describe(Document document)
    {
        if (!document.IsWorkshared)
            return "";

        var worksets = new FilteredWorksetCollector(document).OfKind(WorksetKind.UserWorkset).ToWorksets();
        return $" {worksets.Count(workset => workset.IsOpen)} of {worksets.Count} worksets are open.";
    }

    private static string Quote(IEnumerable<string> names) => string.Join(", ", names.Select(name => $"'{name}'"));
}
