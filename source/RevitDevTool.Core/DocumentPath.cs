namespace RevitDevTool.Core;

public static class DocumentPath
{
    private const string CloudScheme = "cloud://";
    private const string CloudForm = "cloud://{region}/{projectGuid}/{modelGuid}";

    public static ModelPath Parse(string path)
    {
        if (path.StartsWith(CloudScheme, StringComparison.OrdinalIgnoreCase))
            return ParseCloud(path);

        var modelPath = ModelPathUtils.ConvertUserVisiblePathToModelPath(path);
        return modelPath.CloudPath
            ? throw new ArgumentException($"'{path}' is a display name without the ids of the model. Use {CloudForm}.")
            : modelPath;
    }

    public static string Of(Document document)
    {
        if (!document.IsModelInCloud)
            return document.PathName;

        var cloud = document.GetCloudModelPath();
        return OfCloud(cloud.Region, cloud.GetProjectGUID(), cloud.GetModelGUID());
    }

    public static string OfCloud(string region, Guid project, Guid model) => $"{CloudScheme}{region}/{project}/{model}";

    private static ModelPath ParseCloud(string path)
    {
        var parts = path[CloudScheme.Length..].Split('/');
        return parts.Length == 3 && Guid.TryParse(parts[1], out var project) && Guid.TryParse(parts[2], out var model)
            ? ModelPathUtils.ConvertCloudGUIDsToCloudPath(parts[0], project, model)
            : throw new ArgumentException($"'{path}' is not a cloud path. Use {CloudForm}.");
    }
}
