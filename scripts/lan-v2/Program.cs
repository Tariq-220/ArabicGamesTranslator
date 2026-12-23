// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;
using System.Security.Cryptography;
if(args.Length!=2)throw new ArgumentException("Synthetic fixture usage: host temporary-folder");
using var server=new SecureLanServer(args[0],()=>": synthetic snapshot\n\n");
using var offer=server.PrepareLocallyApprovedEnrollment(args[0]);byte[] token=offer.CopyEnrollmentToken();
string dir=args[1];
try
{
    string file=Path.Combine(dir,"offer.tmp");
    await File.WriteAllTextAsync(file,offer.EncodeLocalCode());
    File.Move(file,Path.Combine(dir,"offer.txt"));
}
finally{CryptographicOperations.ZeroMemory(token);}
using var budget=new CancellationTokenSource(TimeSpan.FromSeconds(35));
int tick=0;
while(!File.Exists(Path.Combine(dir,"stop")))
{
    server.Publish("event: subtitle\ndata: {\"text\":\"CROSS_LANGUAGE_ACTUAL\"}\n\n");
    if(tick++%10==0)server.PublishSpeech([0x41,0x42],100);
    await Task.Delay(100,budget.Token);
}
