// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace GameTranslator.Core;

/// <summary>A user-initiated Samsung PIN pairing window. The PIN is never sent
/// on the wire. This is a local-network convenience, not an encrypted channel.</summary>
public sealed class TizenPinPairing
{
    public sealed record Paired(string Device, string Host, string Token, string ServerProof);
    public sealed record Saved(string Device,string Token);
    public event Action<Saved?>? SessionChanged;
    private sealed record Challenge(string Nonce, string Host, long Expires);
    private readonly object gate = new();
    private readonly Dictionary<string, Challenge> challenges = new(StringComparer.Ordinal);
    private TaskCompletionSource<Paired?>? pending;
    private string pin = "";
    private int failed;
    private Paired? paired;
    public static bool ValidDevice(string? id)=>id is { Length:32 } && id.All(char.IsAsciiHexDigit);
    private static bool ValidProof(string? proof)=>proof is { Length:64 } && proof.All(char.IsAsciiHexDigit);
    private static bool Equal(string a,string b)=> CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a),Encoding.ASCII.GetBytes(b));
    private static string Hex(int size)=>Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(size));
    public static string Proof(string pin,string nonce,string device,string purpose)
        => Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.ASCII.GetBytes(pin),Encoding.ASCII.GetBytes(nonce+"|"+device+"|"+purpose)));

    public async Task<Paired?> PairAsync(string code,TimeSpan? timeout=null,CancellationToken cancellationToken=default)
    {
        code = TvCodePairing.Normalize(code);
        if(code.Length!=6)throw new ArgumentException("اكتب رمز Samsung المكوّن من 6 أرقام.");
        var next=new TaskCompletionSource<Paired?>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock(gate)
        {
            pending?.TrySetResult(null); pending=next;pin=code;failed=0;challenges.Clear();
        }
        try { return await next.Task.WaitAsync(timeout??TimeSpan.FromSeconds(60),cancellationToken); }
        catch(TimeoutException) { return null; }
        finally { lock(gate)if(ReferenceEquals(pending,next)){pending=null;pin="";challenges.Clear();} }
    }

    public (int Status,string? Nonce) RequestChallenge(string? device,IPAddress peer)
    {
        if(!ValidDevice(device)||!LocalRequestPolicy.IsLocal(peer))return(400,null);
        lock(gate)
        {
            if(pending is null||pending.Task.IsCompleted)return(404,null);
            if(failed>=5)return(429,null);
            long now=Environment.TickCount64;
            foreach(var exp in challenges.Where(c=>c.Value.Expires<=now).Select(c=>c.Key).ToArray())challenges.Remove(exp);
            if(challenges.Count>=32&&!challenges.ContainsKey(device!))return(429,null);
            var nonce=Hex(16);
            challenges[device!]=new(nonce,peer.ToString(),now+10000);
            return(200,nonce);
        }
    }

    public (int Status,Paired? Pair) Offer(string? device,string? nonce,string? proof,IPAddress peer)
    {
        if(!ValidDevice(device)||!ValidDevice(nonce)||!ValidProof(proof)||!LocalRequestPolicy.IsLocal(peer))return(400,null);
        lock(gate)
        {
            if(pending is null||pending.Task.IsCompleted)return(404,null);
            if(failed>=5)return(429,null);
            if(!challenges.Remove(device!,out var challenge)||challenge.Expires<=Environment.TickCount64||
                challenge.Host!=peer.ToString()||!Equal(challenge.Nonce,nonce!))return(403,null);
            if(!Equal(Proof(pin,nonce!,device!,"offer"),proof!)){failed++;return(failed>=5?429:403,null);}
            var token=Hex(32);
            paired=new(device!,peer.ToString(),token,Proof(pin,nonce!,device!,"accept|"+token));
            SessionChanged?.Invoke(new(device!,token));
            pending.TrySetResult(paired);
            return(200,paired);
        }
    }

    public string? Resume(string? device,string? nonce,string? proof)
    {
        if(!ValidDevice(device)||!ValidDevice(nonce)||!ValidProof(proof))return null;
        lock(gate)
        {
            if(paired is not {} p||p.Device!=device||!Equal(Proof(p.Token,nonce!,device!,"resume"),proof!))return null;
            return Proof(p.Token,nonce!,device!,"resumed");
        }
    }

    public bool IsPaired(string? token)
    {
        lock(gate)return ValidProof(token)&&paired is {} p&&Equal(p.Token,token!);
    }
    public bool Forget(string? token)
    {
        lock(gate)
        {
            if(!ValidProof(token)||paired is not {} p||!Equal(p.Token,token!))return false;
            paired=null;SessionChanged?.Invoke(null);return true;
        }
    }
    public void Restore(Saved? saved)
    {
        lock(gate)
        {
            if(saved is not null&&ValidDevice(saved.Device)&&ValidProof(saved.Token))
                paired=new(saved.Device,"",saved.Token,"");
        }
    }
    public void Revoke()
    {
        lock(gate){paired=null;pending?.TrySetResult(null);pending=null;pin="";challenges.Clear();SessionChanged?.Invoke(null);}
    }
    public void Stop()
    {
        lock(gate){pending?.TrySetResult(null);pending=null;pin="";challenges.Clear();paired=null;}
    }
}
