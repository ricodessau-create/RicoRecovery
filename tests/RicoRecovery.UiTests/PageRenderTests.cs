using System.Diagnostics;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RicoRecovery.App.Converters;
using RicoRecovery.App.Services;
using RicoRecovery.App.ViewModels;
using RicoRecovery.App.Views;
using RicoRecovery.Core.Models;
using Xunit;

namespace RicoRecovery.UiTests;

public sealed class PageRenderTests
{
    [Fact]
    public void EveryPageRendersWithoutXamlOrBindingErrors()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Render();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private static void Render()
    {
        var root = Path.Combine(Path.GetTempPath(), "datarescue-ui-" + Guid.NewGuid().ToString("N"));
        var shots = Environment.GetEnvironmentVariable("UI_SHOTS") ?? Path.Combine(root, "shots");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(shots);

        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

        foreach (var name in new[] { "Colors", "Typography", "Buttons", "Inputs", "Scrolling", "Lists", "Feedback" })
        {
            application.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri($"/DataRescue;component/Theme/{name}.xaml", UriKind.Relative)
            });
        }

        application.Resources.Add("BoolToVisibility", new BooleanToVisibilityConverter());
        application.Resources.Add("InverseBoolToVisibility", new InverseBooleanToVisibilityConverter());
        application.Resources.Add("NullToVisibility", new NullToVisibilityConverter());

        var errors = new BindingErrorListener();
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        PresentationTraceSources.DataBindingSource.Listeners.Add(errors);

        var image = Path.Combine(root, "beispiel.img");
        File.WriteAllBytes(image, new byte[1 << 20]);

        var services = new AppServices(Path.Combine(root, "data"));
        var state = new AppState { Source = ScanSource.FromImage(image) };
        var viewModel = new MainViewModel(services, state);
        var window = new MainWindow(viewModel)
        {
            Width = 1440,
            Height = 900,
            Left = 0,
            Top = 0,
            WindowStartupLocation = WindowStartupLocation.Manual
        };

        window.Show();

        foreach (var page in Enum.GetValues<PageId>())
        {
            state.Navigate(page);
            Settle();

            if (viewModel.CurrentPage is FoundFilesViewModel found)
            {
                found.Files.Add(new FoundFileRowViewModel(
                    new FileSystemEntry("Urlaub 2026.jpg", "/Bilder/Urlaub 2026.jpg", 4_812_331, false, true, null, FileSystemType.Ntfs, DataAvailability.Unallocated, [], null, null),
                    RicoRecovery.Core.Evaluation.RecoverabilityEvaluator.Evaluate(
                        new FileSystemEntry("Urlaub 2026.jpg", "/Bilder/Urlaub 2026.jpg", 4_812_331, false, true, null, FileSystemType.Ntfs, DataAvailability.Unallocated, [], null, null))));
                Settle();
            }

            Assert.True(HasText((DependencyObject)window.Content, viewModel.CurrentPage), $"Die Seite {page} zeigt keinen Inhalt.");

            Save(window, Path.Combine(shots, $"{(int)page:00}-{page}.png"));
        }

        window.Width = window.MinWidth;
        window.Height = window.MinHeight;

        foreach (var page in new[] { PageId.Home, PageId.DiskSelection, PageId.FoundFiles, PageId.Images })
        {
            state.Navigate(page);
            Settle();
            Save(window, Path.Combine(shots, $"klein-{page}.png"));
        }

        window.Close();
        application.Shutdown();

        Assert.True(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
    }

    private static bool HasText(DependencyObject node, object page)
    {
        if (node is ContentControl { Content: var content } control && ReferenceEquals(content, page))
        {
            return Contains<TextBlock>(control);
        }

        return Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(node))
            .Any(index => HasText(VisualTreeHelper.GetChild(node, index), page));
    }

    private static bool Contains<T>(DependencyObject node) =>
        node is T || Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(node))
            .Any(index => Contains<T>(VisualTreeHelper.GetChild(node, index)));

    private static void Settle()
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(700) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void Save(Window window, string path)
    {
        var content = (FrameworkElement)window.Content;
        var area = new Rect(0, 0, content.ActualWidth, content.ActualHeight);
        var visual = new DrawingVisual();

        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(window.Background, null, area);
            context.DrawRectangle(new VisualBrush(content), null, area);
        }

        var bitmap = new RenderTargetBitmap((int)area.Width, (int)area.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private sealed class BindingErrorListener : TraceListener
    {
        public List<string> Messages { get; } = [];

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
            if (!string.IsNullOrWhiteSpace(message))
            {
                Messages.Add(message);
            }
        }
    }
}
