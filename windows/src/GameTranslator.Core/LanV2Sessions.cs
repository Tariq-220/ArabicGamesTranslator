// SPDX-License-Identifier: AGPL-3.0-only
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
namespace GameTranslator.Core;

/// <summary>Source-only LAN v2 registry. Transport must be authenticated TLS;
/// local approval must occur outside this class. Not a TLS/PAKE implementation.
/// Sessions are memory-only; do not serialize keys or log credentials.</summary>
public sealed class LanV2Sessions
{
 private const int MaxSessions=8,MaxChallenges=8;
 private const long SessionMs=24L*60*60*1000,ChallengeMs=15000;
 private readonly object gate=new();
 private readonly Func<long> now;
 private readonly Dictionary<string,Session> sessions=new(StringComparer.Ordinal);
 public LanV2Sessions():this(()=>Environment.TickCount64){}
 internal LanV2Sessions(Func<long> now){this.now=now;}
 private sealed record Challenge(string Path,long Expires);
 private sealed class Session(string peer,string device,byte[] key,long expires)
 {
  internal string Peer { get; }=peer;
  internal string Device { get; }=device;
  internal byte[] Key { get; }=key;
  internal long Expires { get; }=expires;
  internal Dictionary<string,Challenge> Pending {get;}=new(StringComparer.Ordinal);
 }
 public sealed class Issued
 {
  public string Id {get;}
  private readonly byte[] key;
  internal Issued(string id,byte[] key){Id=id;this.key=(byte[])key.Clone();}
  /// <summary>Provision only over approved pinned HTTPS connection; caller erases temporary copy.</summary>
  public byte[] CopyKey()=>(byte[])key.Clone();
  public void Destroy()=>CryptographicOperations.ZeroMemory(key);
  public override string ToString()=>"LAN v2 credential [redacted]";
 }
 internal static bool PrivatePeer(string? peer)
 {
  if(peer is null||!Regex.IsMatch(peer,@"\A(?:[0-9]{1,3}\.){3}[0-9]{1,3}\z",RegexOptions.CultureInvariant))return false;
  var parts=peer.Split('.');var n=new int[4];
  for(int i=0;i<4;i++)if(parts[i].Length>1&&parts[i][0]=='0'||!int.TryParse(parts[i],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out n[i])||n[i]>255)return false;
  return n[0]==10||n[0]==172&&n[1]>=16&&n[1]<=31||n[0]==192&&n[1]==168;
 }
 private static bool ValidId(string? s)=>s is {Length:32}&&s.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
 private static bool ValidProof(string? s)=>s is {Length:64}&&s.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
 public static bool AllowedPath(string? path)=>path is "/v2/events" or "/v2/latest"||path!=null&&Regex.IsMatch(path,@"\A/v2/audio/[a-f0-9]{32}\z",RegexOptions.CultureInvariant);
 private static string NewId()=>Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
 public Issued? IssueConfirmed(string peer,string device,bool locallyApproved,bool authenticatedTls)
 {
  if(!locallyApproved||!authenticatedTls||!PrivatePeer(peer)||!ValidId(device))return null;
  lock(gate)
  {
   long t=now();Prune(t);
   var previous=sessions.FirstOrDefault(e=>e.Value.Device==device).Key;
   if(previous!=null)RevokeLocked(previous); // caller immediately closes revoked streams
   if(sessions.Count>=MaxSessions)return null;
   string id;do{id=NewId();}while(sessions.ContainsKey(id));
   byte[] key=RandomNumberGenerator.GetBytes(32);sessions.Add(id,new(peer,device,key,t+SessionMs));return new(id,key);
  }
 }
 private void Prune(long t)
 {
  foreach(var id in sessions.Where(e=>t>=e.Value.Expires).Select(e=>e.Key).ToArray())RevokeLocked(id);
  foreach(var s in sessions.Values)foreach(var id in s.Pending.Where(e=>t>=e.Value.Expires).Select(e=>e.Key).ToArray())s.Pending.Remove(id);
 }
 private Session? Active(string? id,string peer,long t,bool authenticatedTls)
 {
  if(!authenticatedTls||!ValidId(id)||!PrivatePeer(peer))return null;Prune(t);
  return sessions.TryGetValue(id!,out var s)&&s.Peer==peer?s:null;
 }
 public string? IssueChallenge(string id,string peer,string path,bool authenticatedTls)
 {
  if(!AllowedPath(path))return null;
  lock(gate){long t=now();var s=Active(id,peer,t,authenticatedTls);if(s is null||s.Pending.Count>=MaxChallenges)return null;
   string nonce;do{nonce=NewId();}while(s.Pending.ContainsKey(nonce));
   s.Pending.Add(nonce,new(path,t+ChallengeMs));return nonce;}
 }
 // Exact ASCII transcript shared with Android. Only bodyless GETs allowed.
 public static string Proof(byte[] key,string id,string nonce,string path)
 {
  if(key.Length!=32||!ValidId(id)||!ValidId(nonce)||!AllowedPath(path))throw new ArgumentException("bad LAN v2 proof input");
  return Convert.ToHexStringLower(HMACSHA256.HashData(key,Encoding.ASCII.GetBytes("DEX-LAN-V2\n"+id+"\n"+nonce+"\nGET\n"+path)));
 }
 public bool Authorize(string id,string peer,string nonce,string method,string path,string? supplied,bool authenticatedTls)
 {
  if(!ValidId(nonce))return false;
  lock(gate)
  {
   long t=now();var s=Active(id,peer,t,authenticatedTls);
   if(s is null||!s.Pending.Remove(nonce,out var c)||t>=c.Expires||method!="GET"||c.Path!=path||!ValidProof(supplied))return false;
   return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Proof(s.Key,id,nonce,path)),Encoding.ASCII.GetBytes(supplied!));
  }
 }
 /// <summary>Check at handshake and before each frame; caller closes transport immediately on revoke/expiry.</summary>
 public bool IsActive(string id,string peer,bool authenticatedTls){lock(gate)return Active(id,peer,now(),authenticatedTls)!=null;}
 private bool RevokeLocked(string id){if(!sessions.Remove(id,out var s))return false;CryptographicOperations.ZeroMemory(s.Key);s.Pending.Clear();return true;}
 public bool Revoke(string id){lock(gate)return RevokeLocked(id);}
 public void Clear(){lock(gate){foreach(var s in sessions.Values){CryptographicOperations.ZeroMemory(s.Key);s.Pending.Clear();}sessions.Clear();}}
}
