using Masrah;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

public sealed class MasrahOptions
{
    public int Fps { get; set; } = 60;
    public bool Mouse { get; set; }
    public string? Theme { get; set; }
}

public static class MasrahServices
{
    public static IServiceCollection AddMasrah(this IServiceCollection services, Func<IServiceProvider, MasrahApp> create,
        Action<MasrahOptions>? configure = null)
    {
        services.AddLocalization();
        services.AddOptions<MasrahOptions>().BindConfiguration("Masrah")
            .Validate(o => o.Fps is >= 1 and <= 240, "Masrah:Fps must be between 1 and 240.")
            .Validate(o => o.Theme == null || Theme.IndexOf(o.Theme) >= 0, "Unknown Masrah theme.");
        if (configure != null) services.Configure(configure);
        services.AddSingleton(create);
        services.AddSingleton(sp =>
        {
            var settings = sp.GetRequiredService<IOptions<MasrahOptions>>().Value;
            var stage = sp.GetRequiredService<MasrahApp>().Build().WithMouse(settings.Mouse).WithFrameRate(settings.Fps);
            if (settings.Theme != null) stage.WithTheme(Theme.All[Theme.IndexOf(settings.Theme)]);
            return stage;
        });
        return services.AddHostedService<Runner>();
    }

    private sealed class Runner(Stage stage, IHostApplicationLifetime lifetime, ILogger<Runner> log) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                var result = await stage.RunAsync(stoppingToken).ConfigureAwait(false);
                if (result != 0) log.LogWarning("Masrah exited with code {ExitCode}", result);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            finally { lifetime.StopApplication(); }
        }
    }
}
