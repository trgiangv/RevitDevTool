using CommunityToolkit.Mvvm.Messaging;
using DevTools.Presentation.ViewModels.Messages;
using RevitDevTool.Core;
using RevitDevTool.ViewModel.Settings.Visualization;
using RevitDevTool.Visualization.Contracts;
using RevitDevTool.Visualization.Server;
namespace RevitDevTool.Controllers;

internal static class VisualizationController
{
    private static BoundingBoxVisualizationServer? _boundingBoxVisualizationServer;
    private static MeshVisualizationServer? _meshVisualizationServer;
    private static PolylineVisualizationServer? _polylineVisualizationServer;
    private static SolidVisualizationServer? _solidVisualizationServer;
    private static XyzVisualizationServer? _xyzVisualizationServer;
    private static FaceVisualizationServer? _faceVisualizationServer;
    private static PlaneVisualizationServer? _planeVisualizationServer;

    public static BoundingBoxVisualizationServer BoundingBoxVisualizationServer =>
        _boundingBoxVisualizationServer ??= Host.GetService<BoundingBoxVisualizationServer>();
    public static MeshVisualizationServer MeshVisualizationServer =>
        _meshVisualizationServer ??= Host.GetService<MeshVisualizationServer>();
    public static PolylineVisualizationServer PolylineVisualizationServer =>
        _polylineVisualizationServer ??= Host.GetService<PolylineVisualizationServer>();
    public static SolidVisualizationServer SolidVisualizationServer =>
        _solidVisualizationServer ??= Host.GetService<SolidVisualizationServer>();
    public static XyzVisualizationServer XyzVisualizationServer =>
        _xyzVisualizationServer ??= Host.GetService<XyzVisualizationServer>();
    public static FaceVisualizationServer FaceVisualizationServer =>
        _faceVisualizationServer ??= Host.GetService<FaceVisualizationServer>();
    public static PlaneVisualizationServer PlaneVisualizationServer =>
        _planeVisualizationServer ??= Host.GetService<PlaneVisualizationServer>();

    private static IVisualizationServerLifeCycle[]? _servers;

    private static IVisualizationServerLifeCycle[] Servers =>
        _servers ??=
        [
            BoundingBoxVisualizationServer,
            MeshVisualizationServer,
            PolylineVisualizationServer,
            SolidVisualizationServer,
            XyzVisualizationServer,
            FaceVisualizationServer,
            PlaneVisualizationServer
        ];

    private static IVisualizationViewModel[]? _viewModels;

    private static IVisualizationViewModel[] ViewModels =>
        _viewModels ??=
        [
            Host.GetService<BoundingBoxVisualizationViewModel>(),
            Host.GetService<MeshVisualizationViewModel>(),
            Host.GetService<PolylineVisualizationViewModel>(),
            Host.GetService<SolidVisualizationViewModel>(),
            Host.GetService<XyzVisualizationViewModel>(),
            Host.GetService<FaceVisualizationViewModel>()
        ];

    public static void Start()
    {
        foreach (var server in Servers)
            server.Register();
        foreach (var viewModel in ViewModels)
            viewModel.Initialize();
    }

    public static void Stop()
    {
        foreach (var server in Servers)
            server.Unregister();
    }

    public static void Clear()
    {
        foreach (var server in Servers)
            server.ClearGeometry();
        NotifyGeometryCountChanged();
    }

    public static void NotifyGeometryCountChanged()
    {
        var totalGeometryCount = Servers.Sum(server => server.GeometryCount);
        Host.GetService<IMessenger>().Send(new GeometryCountChangedMessage(totalGeometryCount));
    }

    public static void Refresh()
    {
        foreach (var viewModel in ViewModels)
            viewModel.Refresh();
        RevitContext.ActiveUiDocument?.UpdateAllOpenViews();
    }

    public static void Add(IReadOnlyCollection<object> geometries)
    {
        BoundingBoxVisualizationServer.AddGeometries(geometries.OfType<BoundingBoxXYZ>().Concat(geometries.OfType<Outline>().Select(ToBox)));
        MeshVisualizationServer.AddGeometries(geometries.OfType<Mesh>());
        SolidVisualizationServer.AddGeometries(geometries.OfType<Solid>());
        XyzVisualizationServer.AddGeometries(geometries.OfType<XYZ>());
        FaceVisualizationServer.AddGeometries(geometries.OfType<Face>());
        PlaneVisualizationServer.AddGeometries(geometries.OfType<Plane>());
        PolylineVisualizationServer.AddGeometries(geometries.OfType<GeometryObject>().Where(geometry => geometry is Curve or Edge or PolyLine));
        NotifyGeometryCountChanged();
    }

    private static BoundingBoxXYZ ToBox(Outline outline) => new()
    {
        Min = outline.MinimumPoint,
        Max = outline.MaximumPoint
    };
}
