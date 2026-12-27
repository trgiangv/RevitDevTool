using Autodesk.Revit.UI.Events;

namespace RevitDevTool.Core.Execution;

// ReSharper disable once InvalidXmlDocComment
/// <summary>
/// Subscribes to <see cref="UIApplication.DialogBoxShowing"/> and auto-dismisses
/// all dialogs while the scope is active. Reference-counted for safe nesting.
/// </summary>
internal sealed class DialogSuppressionScope : IDisposable
{
    private static readonly Lock SyncRoot = new();
    private static int _refCount;
    private static EventHandler<DialogBoxShowingEventArgs>? _handler;

    private int _disposed;

    internal DialogSuppressionScope(SuppressedEvents events)
    {
        Acquire(events);
    }

    private static void Acquire(SuppressedEvents events)
    {
        lock (SyncRoot)
        {
            _refCount++;
            if (_refCount != 1) return;
            _handler = (_, args) => OnDialogBoxShowing(events, args);
            RevitContext.UiApplication.DialogBoxShowing += _handler;
        }
    }

    private static void OnDialogBoxShowing(SuppressedEvents events, DialogBoxShowingEventArgs args)
    {
        var answer = AnswerFor(args.DialogId);
        args.OverrideResult(answer);
        events.RecordDialog(args.DialogId, MessageOf(args), answer);
    }

    private static string? MessageOf(DialogBoxShowingEventArgs args) => args switch
    {
        TaskDialogShowingEventArgs task => task.Message,
        MessageBoxShowingEventArgs box => box.Message,
        _ => null,
    };

    private static int AnswerFor(string dialogId) => (int)(dialogId switch
    {
        "TaskDialog_Save_File"
            or "TaskDialog_Save_Family"
            or "TaskDialog_Really_Print_Or_Export_Temp_View_Modes" => TaskDialogResult.No,
        "TaskDialog_Unresolved_References"
            or "TaskDialog_File_Name_In_Use"
            or "TaskDialog_Loading_Transmitted_File" => TaskDialogResult.CommandLink2,
        "TaskDialog_Model_Opened_By_Another_User"
            or "TaskDialog_Close_Project_Without_Saving"
            or "TaskDialog_Save_Changes_To_Local_File" => TaskDialogResult.CommandLink1,
        "TaskDialog_Changes_Not_Saved"
            or "TaskDialog_Local_Changes_Not_Synchronized_With_Central" => TaskDialogResult.CommandLink3,
        "TaskDialog_Project_Not_Saved_Recently" => TaskDialogResult.Cancel,
        _ => TaskDialogResult.Ok,
    });

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        Release();
    }

    private static void Release()
    {
        lock (SyncRoot)
        {
            _refCount--;
            if (_refCount != 0 || _handler is null) return;
            RevitContext.UiApplication.DialogBoxShowing -= _handler;
            _handler = null;
        }
    }
}
