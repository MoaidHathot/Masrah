using Masrah;
using Masrah.Examples;

return await Stage.Create().WithFrameRate(30).WithAdaptiveQuality().EnableDiagnostics().AddScene<City>().RunAsync();
