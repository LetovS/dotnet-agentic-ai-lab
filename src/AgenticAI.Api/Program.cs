using AgenticAI.Api.Application.Chat;
using AgenticAI.Api.DI;

using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddExceptionHandling();

builder.Services.AddControllers();

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddAiOptions()
    .AddOllamaChatClient();

builder.Services.AddScoped<IChatService, ChatService>();

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Agentic AI Lab API",
        Version = "v1",
        Description = "Local laboratory for .NET AI agents and workflows."
    });
});

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Agentic AI Lab API v1");
    });
}

app.MapControllers();

app.Run();

public partial class Program { }
