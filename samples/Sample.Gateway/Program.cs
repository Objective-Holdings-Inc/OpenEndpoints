await using var app = Sample.Gateway.GatewayApp.Create(args);
await app.RunAsync();
