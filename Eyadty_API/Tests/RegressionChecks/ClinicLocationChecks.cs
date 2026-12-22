using System.Net;
using System.Text.Json;
using Eyadty_API.Controllers;
using Eyadty_API.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

internal static class ClinicLocationChecks
{
    public static async Task RunAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddControllers().AddApplicationPart(typeof(ClinicController).Assembly);
        builder.Services.AddOptions<ClinicLocationOptions>()
            .Bind(builder.Configuration.GetSection(ClinicLocationOptions.SectionName))
            .ValidateDataAnnotations().ValidateOnStart();
        await using var app = builder.Build();
        app.MapControllers();
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>()!.Addresses.Single();
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        using var response = await client.GetAsync("/api/clinic/location");
        if (response.StatusCode != HttpStatusCode.OK) throw new Exception("Public location endpoint failed.");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = json.RootElement;
        if (root.GetProperty("nameEn").GetString() != "Jordan University Hospital" ||
            root.GetProperty("nameAr").GetString() != "مستشفى الجامعة الأردنية" ||
            root.GetProperty("latitude").GetDouble() != 32.00690 ||
            root.GetProperty("longitude").GetDouble() != 35.87449 ||
            !root.GetProperty("isDemonstration").GetBoolean() || root.EnumerateObject().Count() != 7)
            throw new Exception("Location contract or demonstration destination is incorrect.");
        Console.WriteLine("PASS: Anonymous clinic location HTTP endpoint returns only public destination data without database or email dependencies.");
        await app.StopAsync();

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ClinicLocation:Latitude"] = "31.9", ["ClinicLocation:IsDemonstration"] = "false"
        }).Build();
        var services = new ServiceCollection();
        services.AddOptions<ClinicLocationOptions>().Bind(configuration.GetSection("ClinicLocation")).ValidateDataAnnotations();
        using var provider = services.BuildServiceProvider();
        var overridden = provider.GetRequiredService<IOptions<ClinicLocationOptions>>().Value;
        if (overridden.Latitude != 31.9 || overridden.IsDemonstration) throw new Exception("Configuration overrides failed.");
        configuration["ClinicLocation:Latitude"] = "91";
        var invalid = new ServiceCollection();
        invalid.AddOptions<ClinicLocationOptions>().Bind(configuration.GetSection("ClinicLocation")).ValidateDataAnnotations();
        using var invalidProvider = invalid.BuildServiceProvider();
        try
        {
            _ = invalidProvider.GetRequiredService<IOptions<ClinicLocationOptions>>().Value;
            throw new Exception("Invalid coordinates were accepted.");
        }
        catch (OptionsValidationException) { }
        Console.WriteLine("PASS: Location configuration supports deployment overrides and rejects out-of-range coordinates.");
    }
}
