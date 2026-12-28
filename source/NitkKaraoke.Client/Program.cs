using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using MudBlazor.Services;
using NitkKaraoke.Client.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.Services.AddMudServices();
builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddScoped<KaraokeClientService>();
builder.Services.AddScoped<TasteProfileService>();
builder.Services.AddScoped<LanguageService>();

await builder.Build().RunAsync();
