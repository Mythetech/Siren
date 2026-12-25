using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Shouldly;
using HttpRequest = Siren.Components.Http.Models.HttpRequest;

namespace Siren.Test.Integration.HttpSendPath;

public class ServerCertificateTests
{
    [Fact(DisplayName = "An untrusted certificate is accepted and its details are reported")]
    public async Task UntrustedCertificate_IsAcceptedAndReported()
    {
        using var certificate = SelfSigned("siren.test");
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(certificate)));
        await using var server = builder.Build();
        server.MapGet("/", (HttpContext ctx) => ctx.Response.WriteAsync("secure"));
        await server.StartAsync();

        var result = await TestHttpRequestClient.Create().SendHttpRequestAsync(
            new HttpRequest { Method = HttpMethod.Get, RequestUri = server.Urls.First(), Content = null! }, CancellationToken.None);

        result.Error.ShouldBeNull();
        result.ResponseText.ShouldBe("secure");
        result.NetworkInfo!.CertificateCommonName.ShouldBe("siren.test");
        result.NetworkInfo.CertificateIssuer.ShouldBe("siren.test");
        result.NetworkInfo.CertificateValidUntil.ShouldBe(new DateTimeOffset(certificate.NotAfter));
        result.NetworkInfo.LocalAddress.ShouldBe("127.0.0.1");
    }

    private static X509Certificate2 SelfSigned(string name)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

        // Windows serves TLS only from a key that has been through a PFX
        return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pfx), null);
    }
}
