using System;
using System.Threading.Tasks;

namespace PetTracker;

// Every user-facing exit waits for the same save/stop operation. Repeated clicks
// cannot start another shutdown, and a failed save leaves the app open to retry.
public sealed class AppQuitController
{
    readonly Func<Task> stop;
    readonly Action shutdown;
    readonly Action<Exception> error;
    bool stopping, complete;

    public AppQuitController(Func<Task> stop, Action shutdown, Action<Exception> error)
    {
        this.stop = stop;
        this.shutdown = shutdown;
        this.error = error;
    }

    public async Task RequestAsync()
    {
        if (stopping || complete)
            return;
        stopping = true;
        try
        {
            await stop();
            shutdown();
            complete = true;
        }
        catch (Exception failure)
        {
            error(failure);
        }
        finally
        {
            stopping = false;
        }
    }
}
