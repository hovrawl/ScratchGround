using Aspire.Hosting.ApplicationModel;

// The browser examples' local loop: publish both WebAssembly builds, then serve them. Each publish is a plain
// `dotnet publish` run as a resource, so its output shows in the dashboard's console logs, and the server waits for
// both to finish successfully before it starts.
IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);

string repositoryRoot = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", ".."));

// Debug builds by default, so .NET's build carries its symbols and NetWasm's carries C# line numbers in stack
// traces. Pass --Configuration Release to try the builds a deployment would ship.
string configuration = builder.Configuration["Configuration"] ?? "Debug";

IResourceBuilder<ExecutableResource> client = builder
    .AddExecutable("publish-client", "dotnet", repositoryRoot,
        "publish", "Apps/ScratchGround.Web.Client", "-c", configuration, "-o", "artifacts/web-client");

// The first NetWasm publish downloads NetWasm's SDK and build tools from nuget.org (about 330 MB).
IResourceBuilder<ExecutableResource> netWasm = builder
    .AddExecutable("publish-netwasm", "dotnet", repositoryRoot,
        "publish", "Apps/ScratchGround.Web.NetWasm", "-c", configuration, "-o", "artifacts/web-netwasm");

// The browser Designer, served by the same server at /designer/.
IResourceBuilder<ExecutableResource> designer = builder
    .AddExecutable("publish-designer", "dotnet", repositoryRoot,
        "publish", "ScratchGround.Designer.Web", "-c", configuration, "-o", "artifacts/designer-web",
        "-p:CompressionEnabled=false");

builder.AddDotnetProject("web", Path.Combine(repositoryRoot, "Apps", "ScratchGround.Web.Server"))
    .WithHttpEndpoint()
    .WaitForCompletion(client)
    .WaitForCompletion(netWasm)
    .WaitForCompletion(designer)
    .WithEnvironment("ClientRoot", Path.Combine(repositoryRoot, "artifacts", "web-client", "wwwroot"))
    .WithEnvironment("NetWasmRoot", Path.Combine(repositoryRoot, "artifacts", "web-netwasm"))
    .WithEnvironment("DesignerRoot", Path.Combine(repositoryRoot, "artifacts", "designer-web", "wwwroot"))
    .WithUrls(context =>
    {
        // The dashboard links each build's page: the site's root and /netwasm/.
        foreach (ResourceUrlAnnotation site in context.Urls.Where(url => url.Endpoint is not null).ToList())
        {
            site.DisplayText = ".NET build";
            context.Urls.Add(new ResourceUrlAnnotation
            {
                Url = site.Url.TrimEnd('/') + "/netwasm/",
                DisplayText = "NetWasm build",
                Endpoint = site.Endpoint
            });
            context.Urls.Add(new ResourceUrlAnnotation
            {
                Url = site.Url.TrimEnd('/') + "/designer/",
                DisplayText = "Designer",
                Endpoint = site.Endpoint
            });
        }
    });

builder.Build().Run();
