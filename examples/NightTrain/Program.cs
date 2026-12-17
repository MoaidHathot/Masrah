using Masrah;
using Masrah.Examples;

return await Stage.Create().WithFrameRate(30).EnableDiagnostics().AddScene<City>().RunAsync();
