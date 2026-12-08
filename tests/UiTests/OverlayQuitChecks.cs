using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Collections.Generic;

namespace PetTracker;

static class OverlayQuitChecks
{
    static IEnumerable<DependencyObject> Children(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var nested in Children(child)) yield return nested;
        }
    }

    public static void Run(Action<bool, string> check, string folder, WorkerView view, Action<int> pump, Action<Window> show)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        try
        {
            void Until(Func<bool> done)
            {
                var deadline = DateTime.UtcNow.AddSeconds(5);
                while (!done())
                {
                    if (DateTime.UtcNow >= deadline) throw new TimeoutException("Quit fixture did not finish");
                    pump(10);
                }
            }
            Button Cross(PetTrackerOverlay overlay) => Children(overlay).OfType<Button>().Single(b =>
                AutomationProperties.GetName(b) == "Quit Pet Tracker");

            using (var host = new Host(Path.Combine(folder, "overlay-quit-pending"), false))
            {
                host.Preview(view with { Settings = new() { Visible = true } });
                var overlay = host.Overlay!; show(overlay);
                var savedAndStopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                int requests = 0, closed = 0, failures = 0;
                var quit = new AppQuitController(() => { requests++; return savedAndStopped.Task; },
                    () => { closed++; host.Dispose(); }, _ => failures++);
                host.QuitAction = quit.RequestAsync;
                var cross = Cross(overlay);
                cross.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                check(requests == 1 && closed == 0 && overlay.IsVisible && host.PetOverlayPreferences.Visible,
                    "Tracker cross requests quit and stays visible until saving and capture shutdown finish");
                cross.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                overlay.Close(); pump(20);
                check(requests == 1 && closed == 0, "Repeated cross and native Close share a single pending shutdown");
                savedAndStopped.SetResult(); Until(() => closed == 1);
                check(!overlay.IsVisible && failures == 0 && host.PetOverlayPreferences.Visible,
                    "Completed quit closes the overlay without persisting a hidden-on-next-launch preference");
                quit.RequestAsync().GetAwaiter().GetResult();
                host.Dispose();
                check(requests == 1 && closed == 1, "A completed quit and repeated disposal cannot restart shutdown");
            }

            using (var host = new Host(Path.Combine(folder, "overlay-quit-native"), false))
            {
                host.Preview(view with { Settings = new() { Visible = true } });
                var overlay = host.Overlay!; show(overlay);
                int closed = 0, failures = 0;
                var quit = new AppQuitController(() => Task.CompletedTask,
                    () => { closed++; host.Dispose(); }, _ => failures++);
                host.QuitAction = quit.RequestAsync;
                overlay.Close(); Until(() => closed == 1 || failures > 0);
                check(closed == 1 && failures == 0 && !overlay.IsVisible,
                    "Native Close and Alt+F4 can quit after leaving WPF Closing without recursive Close errors");
            }

            using (var host = new Host(Path.Combine(folder, "overlay-quit-retry"), false))
            {
                host.Preview(view with { Settings = new() { Visible = true } });
                var overlay = host.Overlay!; show(overlay);
                int requests = 0, closed = 0, failures = 0;
                var quit = new AppQuitController(() => ++requests == 1
                    ? Task.FromException(new IOException("Synthetic save failure")) : Task.CompletedTask,
                    () => { closed++; host.Dispose(); }, _ => failures++);
                host.QuitAction = quit.RequestAsync;
                Cross(overlay).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                check(requests == 1 && closed == 0 && failures == 1 && overlay.IsVisible && host.PetOverlayPreferences.Visible,
                    "A failed save reports failure and keeps the tracker available instead of hiding or discarding progress");
                Cross(overlay).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Until(() => closed == 1);
                check(requests == 2 && failures == 1 && !overlay.IsVisible,
                    "The cross retries shutdown successfully after a temporary save failure");
            }
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }
}
