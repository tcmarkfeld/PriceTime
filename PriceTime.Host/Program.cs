using PriceTime.Messaging.Extensions;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddPriceTimeMessaging(builder.Configuration);

var host = builder.Build();
await host.RunAsync();
