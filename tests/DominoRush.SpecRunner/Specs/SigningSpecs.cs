using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace DominoRush.SpecRunner;

/// <summary>Package signing: a code-signing certificate signs every managed DLL, a verifier accepts it, and a tampered DLL is refused.</summary>
internal static class SigningSpecs
{
    [Spec("SIGN-01", "Authenticode package signing: sign every managed DLL, verify the signer, and refuse a tampered DLL")]
    public static async Task SignedPackage()
    {
        string root = Path.Combine(Path.GetTempPath(), "DominoRushSpecs", Guid.NewGuid().ToString("N"));
        X509Certificate2? certificate = null;
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "app"));
            string sourceDll = Path.Combine(RepoPaths.Root, "src", "DominoRush.Server", "bin", "Release", "net10.0", "DominoRush.Server.dll");
            string targetDll = Path.Combine(root, "app", "DominoRush.Server.dll");
            File.Copy(sourceDll, targetDll);

            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=DominoRush Spec Signing", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: false));
            var usage = new OidCollection { new Oid("1.3.6.1.5.5.7.3.3") };
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(usage, critical: false));
            using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            byte[] pfx = created.Export(X509ContentType.Pfx, "spec");
            certificate = X509CertificateLoader.LoadPkcs12(pfx, "spec", X509KeyStorageFlags.PersistKeySet | X509KeyStorageFlags.UserKeySet);
            store.Open(OpenFlags.ReadWrite);
            store.Add(certificate);
            string thumbprint = certificate.Thumbprint;

            var signed = ChildProcess.StartScript("sign-package.ps1", "-AppDirectory", Path.Combine(root, "app"), "-Thumbprint", thumbprint);
            var signedResult = await signed.WaitAsync(TimeSpan.FromSeconds(60));
            Check.Equal(0, signedResult.ExitCode, "signing: " + signedResult.Output);
            var verified = ChildProcess.StartScript("verify-signatures.ps1", "-AppDirectory", Path.Combine(root, "app"), "-Thumbprint", thumbprint);
            var verifiedResult = await verified.WaitAsync(TimeSpan.FromSeconds(60));
            Check.Equal(0, verifiedResult.ExitCode, "verification: " + verifiedResult.Output);

            await using (var stream = new FileStream(targetDll, FileMode.Append, FileAccess.Write, FileShare.None))
            {
                stream.WriteByte(0x5A);
            }

            var tampered = ChildProcess.StartScript("verify-signatures.ps1", "-AppDirectory", Path.Combine(root, "app"), "-Thumbprint", thumbprint);
            var tamperedResult = await tampered.WaitAsync(TimeSpan.FromSeconds(60));
            Check.Equal(1, tamperedResult.ExitCode, "a tampered DLL is refused: " + tamperedResult.Output);
        }
        finally
        {
            if (certificate is not null)
            {
                try { store.Remove(certificate); } catch (CryptographicException) { }
            }
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }
}

