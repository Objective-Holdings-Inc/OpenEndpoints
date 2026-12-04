using Sample.Orders.Endpoints;
using Sample.Orders.Groups;

[assembly: OpenEndpoints.OpenEndpointsRoot(typeof(OrdersGroup))]

var builder = WebApplication.CreateSlimBuilder(args);
builder.Services.AddTransient<ListOrdersEndpoint>();
builder.Services.AddTransient<GetOrderEndpoint>();
builder.Services.AddTransient<CreateOrderEndpoint>();
builder.Services.AddTransient<ListItemsEndpoint>();
builder.Services.AddTransient<HealthEndpoint>();
var app = builder.Build();
OrdersGroup.Register(app);
SystemGroup.Register(app);
app.Run();
