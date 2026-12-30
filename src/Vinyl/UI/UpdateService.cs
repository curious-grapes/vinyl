using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vinyl.Core;
using Vinyl.UI.Views;

namespace Vinyl.UI;

/// <summary>Looks for a new version at start and once a day, and updates when the button in the title bar is pressed.</summary>
public sealed class UpdateService
{
    readonly AppState s; readonly Action quit;
    DateTime asked; bool asking; DispatcherTimer? timer;
    /// <summary>Asking and getting (replaced in tests).</summary>
    public Func<Task<NewVersion?>> Look = Updater.Look;
    public Func<NewVersion, Action<double>, Func<Task>, Task> Get = (v, p, ready) => Updater.Get(v, App.Args, p, ready);

    public UpdateService(AppState s, Action quit) { this.s = s; this.quit = quit; s.Updates = this; }

    public NewVersion? Found { get; private set; }
    /// <summary>0 to 1 while the new version is downloaded, else null.</summary>
    public double? Progress { get; private set; }
    /// <summary>The download moved on. Doesn't draw the window again.</summary>
    public event Action? Moved;
    public bool Shown => Progress != null || (Found != null && s.S.CheckUpdates);

    public static void Start(AppState s, MainWindow win)
    {
        if (!Updater.Available) return;
        var u = new UpdateService(s, win.Quit);
        // the start is over by then
        DispatcherTimer.RunOnce(() => { _ = Task.Run(Updater.Clean); _ = u.Check(); }, TimeSpan.FromSeconds(4));
        u.timer = new DispatcherTimer(TimeSpan.FromHours(1), DispatcherPriority.Background, (_, _) => { if (DateTime.UtcNow - u.asked > TimeSpan.FromHours(24)) _ = u.Check(); });
        u.timer.Start();
        win.Closed += (_, _) => u.timer.Stop();
    }

    public async Task Check()
    {
        if (!s.S.CheckUpdates || asking || Progress != null) return;
        asking = true;
        try
        {
            var was = Found; Found = await Look(); asked = DateTime.UtcNow;
            if (Found != was) s.Touch();
        }
        catch (Exception e) { Log.Note("update check: " + e.GetType().Name); } // no internet: again in an hour
        finally { asking = false; }
    }

    /// <summary>Downloads the new version, then Vinyl closes and the new one opens.</summary>
    public async Task Begin(bool evenWithEdits = false)
    {
        if (Found is not { } v || Progress != null) return;
        if (TagEditorView.HasEdits && !evenWithEdits)
        {
            s.ShowToast(new Notice("info", "Your tag changes aren't saved yet", "Vinyl closes for the update", "Update anyway", () => _ = Begin(true), Ms: 9000));
            return;
        }
        Progress = 0; s.Touch();
        try
        {
            await Get(v, p => Dispatcher.UIThread.Post(() => { if (Progress is { } now && p - now >= 0.01) { Progress = p; Moved?.Invoke(); } }), async () =>
            {
                // never in the middle of writing into music files, or over something typed meanwhile
                while (CoversView.Writing(s) || (TagEditorView.HasEdits && !evenWithEdits)) await Task.Delay(300);
            });
            quit();
        }
        catch (Exception e)
        {
            Log.Error("update", e); Progress = null; s.Touch();
            s.ShowToast(new Notice("miss", "Couldn't update Vinyl", e is HttpRequestException or OperationCanceledException ? "The download stopped. Is there internet?" : e.Message, "Try again", () => _ = Begin(evenWithEdits), Ms: 9000));
        }
    }

    /// <summary>Said by the new version after an update.</summary>
    public static void Welcome(AppState s, string result) => s.ShowToast(result == "ok"
        ? new Notice("ok", "Vinyl is up to date", "This is version " + Updater.Mine, Ms: 5000)
        : new Notice("miss", "Couldn't update Vinyl", "This is still version " + Updater.Mine, Ms: 9000));

    public Control Button()
    {
        var b = Ui.Btn(Ui.Center(new UpdateIcon(this)), () => _ = Begin(), null, 6, null, C.Dim2, "ghost").Name("Update Vinyl");
        b.Width = b.Height = 36;
        ToolTip.SetTip(b, Progress != null ? "Downloading version " + Found?.Number : "Update to version " + Found?.Number);
        return b;
    }
}

/// <summary>An arrow down in a circle, with a green dot at its lower right. While downloading the circle fills up.</summary>
public sealed class UpdateIcon : Panel
{
    readonly UpdateService u; readonly Arc? done;
    public Ellipse Dot { get; }

    public UpdateIcon(UpdateService u)
    {
        this.u = u; Width = Height = 18; IsHitTestVisible = false;
        if (u.Progress != null)
        {
            Children.Add(new Ellipse { Stroke = Ui.B(C.Line), StrokeThickness = 1.8, Margin = new Thickness(0.9) });
            Children.Add(done = new Arc { Stroke = Ui.B(C.Green), StrokeThickness = 1.8, StartAngle = -90, StrokeLineCap = PenLineCap.Round, Margin = new Thickness(0.9) });
            Children.Add(Ui.Icon("updating", 18, null, 1.9));
        }
        else Children.Add(Ui.Icon("update", 18, null, 1.9));
        Children.Add(Dot = new Ellipse { Width = 7, Height = 7, Fill = Ui.B(C.Green), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -1, -1), IsVisible = u.Progress == null });
        Move();
    }
    void Move() { if (done != null) done.SweepAngle = 360 * (u.Progress ?? 0); }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); u.Moved += Move; Move(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); u.Moved -= Move; }
}
