using System.Numerics;
using System.Runtime.ExceptionServices;

namespace Masrah;

public sealed partial class PixelSurface
{
    // One reusable work item per surface. The calling thread processes strips
    // too: even a saturated thread pool cannot prevent a pass from finishing.
    private sealed class ShaderPass(PixelSurface surface) : IThreadPoolWorkItem
    {
        private readonly object gate = new();
        private int queued, active, nextRow, rowsPerStrip;
        private Func<Pixel, Rgb>? shader;
        private ExecutionContext? context;
        private ExceptionDispatchInfo? failure;
        private Vector2 mouse;
        private float time;

        public void Run(int workers, Func<Pixel, Rgb> draw, float seconds, Vector2 pointer)
        {
            lock (gate)
            {
                if (shader is not null) throw new InvalidOperationException("A shader is already drawing this surface.");
                shader = draw;
                context = ExecutionContext.Capture();
                time = seconds;
                mouse = pointer;
                nextRow = 0;
                rowsPerStrip = Math.Max(1, surface.Height / (workers * 8));
                // Helpers that didn't get scheduled last frame may join this
                // pass instead. Never build up a queue of stale frames.
                while (queued < workers - 1 && ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false)) queued++;
            }

            DrawStrips();
            lock (gate)
            {
                while (active != 0) Monitor.Wait(gate);
                shader = null;
                context = null;
                var error = failure;
                failure = null;
                error?.Throw();
            }
        }

        void IThreadPoolWorkItem.Execute()
        {
            lock (gate)
            {
                queued--;
                if (shader is null) return;
                active++;
            }
            try
            {
                if (context is null) DrawStrips();
                else ExecutionContext.Run(context, static pass => ((ShaderPass)pass!).DrawStrips(), this);
            }
            finally
            {
                lock (gate)
                    if (--active == 0) Monitor.Pulse(gate);
            }
        }

        private void DrawStrips()
        {
            try
            {
                while (true)
                {
                    var end = Interlocked.Add(ref nextRow, rowsPerStrip);
                    var start = end - rowsPerStrip;
                    if (start >= surface.Height) return;
                    surface.ShadeRows(shader!, time, mouse, start, Math.Min(end, surface.Height));
                }
            }
            catch (Exception e)
            {
                // Propagate to the owner only after all in-flight writes stop.
                Interlocked.Exchange(ref nextRow, surface.Height);
                Interlocked.CompareExchange(ref failure, ExceptionDispatchInfo.Capture(e), null);
            }
        }
    }
}
