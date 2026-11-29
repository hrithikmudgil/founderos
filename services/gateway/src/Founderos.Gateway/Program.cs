using Founderos.Gateway;

var builder = WebApplication.CreateBuilder(args);
builder.ConfigureGateway();

var app = builder.Build();
app.UseGateway();
app.Run();
