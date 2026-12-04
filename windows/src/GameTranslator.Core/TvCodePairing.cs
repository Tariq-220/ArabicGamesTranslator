// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;using System.Net.NetworkInformation;using System.Net.Sockets;using System.Security.Cryptography;using System.Text;
namespace GameTranslator.Core;
/// <summary>One-time TV code over the LAN. Codes and provider keys are never broadcast.</summary>
public static class TvCodePairing{
 public const int Port=8789;
 public static string Normalize(string code)=>new(code.Where(char.IsDigit).Select(c=>(char)('0'+char.GetNumericValue(c))).ToArray());
 public static string Proof(string code,string nonce,string salt,string purpose)=>Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.ASCII.GetBytes(code),Encoding.ASCII.GetBytes(nonce+"|"+salt+"|"+purpose)));
 static bool Private(IPAddress ip){var b=ip.GetAddressBytes();return b.Length==4&&(b[0]==10||b[0]==192&&b[1]==168||b[0]==172&&b[1] is >=16 and <=31);}
 public static bool Challenge(string body,string nonce,out string salt){var p=body.Split(' ');salt=p.Length==3?p[2]:"";return p.Length==3&&p[0]=="AGTV_CHALLENGE_V1"&&p[1]==nonce&&salt.Length==32&&salt.All(char.IsAsciiHexDigit);}
 public static async Task<string?> ConnectAsync(string code,int httpPort,CancellationToken cancel=default){
  code=Normalize(code);if(code.Length!=8||httpPort is <1 or >65535)throw new ArgumentException("اكتب رمز الشاشة المكوّن من 8 أرقام.");
  using var budget=CancellationTokenSource.CreateLinkedTokenSource(cancel);budget.CancelAfter(TimeSpan.FromSeconds(7));using var udp=new UdpClient(AddressFamily.InterNetwork){EnableBroadcast=true};udp.Client.Bind(new IPEndPoint(IPAddress.Any,0));
  string nonce=Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));var query=Encoding.ASCII.GetBytes("AGTV_DISCOVER_V1 "+nonce);var broadcasts=new HashSet<IPAddress>{IPAddress.Broadcast};
  foreach(var nic in NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up&&n.NetworkInterfaceType!=NetworkInterfaceType.Loopback))foreach(var u in nic.GetIPProperties().UnicastAddresses.Where(u=>u.Address.AddressFamily==AddressFamily.InterNetwork&&Private(u.Address))){var ip=u.Address.GetAddressBytes();var mask=u.IPv4Mask.GetAddressBytes();broadcasts.Add(new IPAddress(ip.Select((b,i)=>(byte)(b|~mask[i])).ToArray()));}
  var challenges=new Dictionary<string,string>();
  try{for(int round=0;round<3;round++){
   foreach(var target in broadcasts)try{await udp.SendAsync(query,new IPEndPoint(target,Port),budget.Token);}catch(SocketException){}
   long until=Environment.TickCount64+1800;
   while(Environment.TickCount64<until){using var receive=CancellationTokenSource.CreateLinkedTokenSource(budget.Token);receive.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(1,until-Environment.TickCount64)));UdpReceiveResult packet;try{packet=await udp.ReceiveAsync(receive.Token);}catch(OperationCanceledException)when(!budget.IsCancellationRequested){break;}
    if(!Private(packet.RemoteEndPoint.Address)||packet.RemoteEndPoint.Port!=Port||packet.Buffer.Length>256)continue;string body=Encoding.ASCII.GetString(packet.Buffer),host=packet.RemoteEndPoint.Address.ToString();
    if(Challenge(body,nonce,out var salt)){challenges[host]=salt;string auth="AGTV_AUTH_V1 "+nonce+" "+httpPort+" "+Proof(code,nonce,salt,httpPort.ToString(System.Globalization.CultureInfo.InvariantCulture));await udp.SendAsync(Encoding.ASCII.GetBytes(auth),packet.RemoteEndPoint,budget.Token);}
    else if(challenges.TryGetValue(host,out var known)&&body=="AGTV_OK_V1 "+nonce+" "+Proof(code,nonce,known,"ok"))return host;
   }
  }}catch(OperationCanceledException)when(!cancel.IsCancellationRequested){}return null;
 }
}
