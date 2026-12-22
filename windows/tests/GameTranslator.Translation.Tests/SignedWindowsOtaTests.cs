// SPDX-License-Identifier: AGPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameTranslator.Translation;
using Xunit;
public class SignedWindowsOtaTests
{
    static readonly Version Current=new(0,5,49);
    static readonly WindowsOtaManifest.Artifact Item=new("Tariq-220/ArabicGamesTranslator","stable","v0.5.50",new(0,5,50),"ArabicGames-Windows-0.5.50-Full-Install.zip",123,new string('a',64));
    static byte[] Sign(ECDsa key, WindowsOtaManifest.Artifact item)
      => JsonSerializer.SerializeToUtf8Bytes(new { format=WindowsOtaManifest.Domain, repository=item.Repository,
        channel=item.Channel, tag=item.Tag, version=item.Version.ToString(3), asset=item.Asset, size=item.Size,
        sha256=item.Sha256, signature=Convert.ToBase64String(key.SignData(WindowsOtaManifest.Canonical(item),HashAlgorithmName.SHA256,DSASignatureFormat.Rfc3279DerSequence)) });
    [Fact] public void CanonicalAndValidSignature()
    {
      using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
      var expected="DEX-WINDOWS-OTA-V1\nrepository=Tariq-220/ArabicGamesTranslator\nchannel=stable\ntag=v0.5.50\nversion=0.5.50\nasset=ArabicGames-Windows-0.5.50-Full-Install.zip\nsize=123\nsha256="+new string('a',64)+"\n";
      Assert.Equal(expected,Encoding.ASCII.GetString(WindowsOtaManifest.Canonical(Item)));
      WindowsOtaManifest.Verify(Sign(key,Item),Item,key.ExportSubjectPublicKeyInfo(),Current);
    }
    [Fact] public void ChangedManifestAndMissingSignatureAndDuplicateFail()
    {
      using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
      var pin=key.ExportSubjectPublicKeyInfo();
      var signed=Encoding.UTF8.GetString(Sign(key,Item));
      foreach(var json in new[]{signed.Replace("\"size\":123","\"size\":124"),
          signed.Replace("\"channel\":\"stable\"","\"channel\":\"preview\""),
          signed.Replace("\"repository\":","\"repository\":\"wrong/repo\",\"repository\":"),
          signed[..signed.IndexOf(",\"signature\"")]+"}", "{}"})
        Assert.Throws<InvalidDataException>(()=>WindowsOtaManifest.Verify(Encoding.UTF8.GetBytes(json),Item,pin,Current));
      foreach(var alt in new[]{Item with{Size=124},Item with{Sha256=new string('b',64)},
          Item with{Channel="preview",Tag="preview-0.5.50"},Item with{Asset="ArabicGames-Windows-0.5.50-Update.zip"},
          Item with{Version=new(0,5,51),Tag="v0.5.51",Asset="ArabicGames-Windows-0.5.51-Full-Install.zip"}})
        Assert.Throws<InvalidDataException>(()=>WindowsOtaManifest.Verify(Sign(key,Item),alt,pin,Current));
    }
    [Fact] public void WrongKeyAndRollbackFail()
    {
      using var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);
      using var other=ECDsa.Create(ECCurve.NamedCurves.nistP256);
      var signed=Sign(key,Item);
      Assert.Throws<InvalidDataException>(()=>WindowsOtaManifest.Verify(signed,Item,other.ExportSubjectPublicKeyInfo(),Current));
      Assert.Throws<InvalidDataException>(()=>WindowsOtaManifest.Verify(signed,Item,key.ExportSubjectPublicKeyInfo(),new(0,5,50)));
      Assert.Throws<InvalidDataException>(()=>WindowsOtaManifest.Verify(signed,Item,key.ExportSubjectPublicKeyInfo(),new(0,5,51)));
    }
    [Fact] public void ProductionTrustRootMatchesOwnerProvisionedFingerprint()
    {
      using var stream=typeof(SignedGitHubUpdateClient).Assembly.GetManifestResourceStream("Dex.Windows.Ota.PublicKey.spki");
      Assert.NotNull(stream);
      using var bytes=new MemoryStream();
      stream!.CopyTo(bytes);
      var pin=bytes.ToArray();
      Assert.Equal(91,pin.Length);
      Assert.Equal("c3147038b6c158d4ebd6615abebc166c29a1d8aa860a610f3616fac2ce57d6c6",Convert.ToHexString(SHA256.HashData(pin)).ToLowerInvariant());
      using var key=ECDsa.Create();
      key.ImportSubjectPublicKeyInfo(pin,out int used);
      Assert.Equal(pin.Length,used);
      Assert.Equal(256,key.KeySize);
      Assert.Equal("1.2.840.10045.3.1.7",key.ExportParameters(false).Curve.Oid.Value);
    }
}
