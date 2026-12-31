using AgenticAI.Api.Tests.Fakes;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AgenticAI.Api.Tests.Infrastructure;

public sealed class ChatApiFactory : WebApplicationFactory<Program>
{
    public FakeChatClient FakeChatClient { get; }

    public ChatApiFactory(string responseText)
    {
        FakeChatClient = new FakeChatClient(responseText);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IChatClient>();

            services.AddSingleton<IChatClient>(FakeChatClient);
        });
    }
}
