// SPDX-License-Identifier: AGPL-3.0-only
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace GameTranslator.Translation;

/// <summary>Only a verified, versioned moderation contract permits a contribution.
/// HTTPS GETs never use the optional contribution capability.</summary>
public sealed class SharedReviewedTransport
{
    private readonly HttpClient http;
    private volatile bool ready;
    public bool Ready=>ready;
    public SharedReviewedTransport(HttpMessageHandler? handler=null)
    {
        http=new HttpClient(handler??new HttpClientHandler{AllowAutoRedirect=false}){
            BaseAddress=new Uri(SharedDialogueMemory.Origin),Timeout=TimeSpan.FromSeconds(10)};
    }
    private static async Task<string?> ReadBounded(HttpResponseMessage response,int max,CancellationToken token)
    {
        if(response.StatusCode!=HttpStatusCode.OK||response.Content.Headers.ContentLength>max)return null;
        await using var input=await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var output=new MemoryStream();
        var buffer=new byte[8192];int count;
        while((count=await input.ReadAsync(buffer,token).ConfigureAwait(false))>0)
        {
            if(output.Length+count>max)return null;
            output.Write(buffer,0,count);
        }
        try{return new UTF8Encoding(false,true).GetString(output.ToArray());}
        catch(DecoderFallbackException){return null;}
    }
    private async Task<bool> CheckAsync(CancellationToken token)
    {
        ready=false;
        using var budget=CancellationTokenSource.CreateLinkedTokenSource(token);budget.CancelAfter(TimeSpan.FromSeconds(10));token=budget.Token;
        try
        {
            using var response=await http.GetAsync("/v2/contract",HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            var raw=await ReadBounded(response,2048,token).ConfigureAwait(false);
            if(raw is null)return false;
            using var doc=JsonDocument.Parse(raw);
            var value=doc.RootElement;
            if(value.ValueKind!=JsonValueKind.Object||value.EnumerateObject().Count()!=4||
               !value.TryGetProperty("format",out var format)||format.ValueKind!=JsonValueKind.String||
               format.GetString()!="dex-pending-review-v2")return false;
            foreach(var name in new[]{"pending_private","reviewed_only","reviewer_configured"})
                if(!value.TryGetProperty(name,out var flag)||flag.ValueKind!=JsonValueKind.True)return false;
            ready=true;return true;
        }
        catch(Exception error)when(error is HttpRequestException or IOException or JsonException or OperationCanceledException){return false;}
    }
    public async Task<bool> SubmitAsync(IReadOnlyList<SharedDialogueMemory.Pair> pairs,string capability,CancellationToken token)
    {
        if(pairs.Count is <1 or >16||capability.Length!=64||!capability.All(c=>c is >= 'a' and <= 'f' or >= '0' and <= '9'))return false;
        if(pairs.Any(pair=>SharedDialogueMemory.Candidate(pair.Game,pair.Source,pair.Arabic)!=pair))return false;
        if(!await CheckAsync(token).ConfigureAwait(false)||token.IsCancellationRequested)return false;
        using var budget=CancellationTokenSource.CreateLinkedTokenSource(token);budget.CancelAfter(TimeSpan.FromSeconds(10));token=budget.Token;
        try
        {
            using var request=new HttpRequestMessage(HttpMethod.Post,"/v1/contribute");
            request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",capability);
            request.Content=JsonContent.Create(pairs,options:new JsonSerializerOptions(JsonSerializerDefaults.Web));
            token.ThrowIfCancellationRequested();
            using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            var raw=await ReadBounded(response,2048,token).ConfigureAwait(false);
            if(raw is null)return false;
            using var json=JsonDocument.Parse(raw);
            return json.RootElement.ValueKind==JsonValueKind.Object&&
                json.RootElement.TryGetProperty("accepted",out var accepted)&&accepted.ValueKind==JsonValueKind.Number&&accepted.TryGetInt32(out var count)&&count==pairs.Count;
        }
        catch(Exception error)when(error is HttpRequestException or IOException or JsonException or OperationCanceledException){return false;}
    }
    public async Task<string?> GetReviewedPackAsync(CancellationToken token=default)
    {
        if(!await CheckAsync(token).ConfigureAwait(false))return null;
        using var budget=CancellationTokenSource.CreateLinkedTokenSource(token);budget.CancelAfter(TimeSpan.FromSeconds(10));token=budget.Token;
        try
        {
            using var response=await http.GetAsync("/v1/pack",HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            if(!string.Equals(response.Content.Headers.ContentType?.MediaType,"application/x-ndjson",StringComparison.OrdinalIgnoreCase))return null;
            return await ReadBounded(response,4_000_000,token).ConfigureAwait(false);
        }
        catch(Exception error)when(error is HttpRequestException or IOException or OperationCanceledException){return null;}
    }
}

/// <summary>Approved shared corrections are separate from personal/provider history.
/// The legacy shared-dialogue.jsonl path is intentionally never read.</summary>
public sealed class SharedReviewedMemory
{
    private readonly SharedReviewedTransport transport;
    private readonly string path;
    private readonly object gate=new();
    private Dictionary<string,string> pairs=new(StringComparer.Ordinal);
    private bool initialized,refreshing;
    private DateTime checkedAt=DateTime.MinValue;
    private string status="التصحيحات المشتركة المراجعة لم تُحدّث بعد.";
    public SharedReviewedMemory(string directory,SharedReviewedTransport transport)
    {
        this.transport=transport;path=Path.Combine(directory,"shared-reviewed-v2.jsonl");
    }
    public string Status{get{lock(gate)return status;}}
    private static string Key(string game,string source)=>CommunityCorrections.GameKey(game)+"\n"+
        System.Text.RegularExpressions.Regex.Replace(source.Trim().Replace('’','\''),@"\s+"," ").ToLowerInvariant();

    public static Dictionary<string,string> ParseReviewed(string data)
    {
        if(data.Length is <1 or >4_000_000)throw new InvalidDataException("Invalid shared reviewed pack");
        var result=new Dictionary<string,string>(StringComparer.Ordinal);int rows=0;
        using var reader=new StringReader(data);
        while(reader.ReadLine() is {} line)
        {
            if(string.IsNullOrWhiteSpace(line))continue;
            if(++rows>12000||line.Length>5000)throw new InvalidDataException("Shared reviewed pack too large");
            using var json=JsonDocument.Parse(line);
            var row=json.RootElement;
            if(row.ValueKind!=JsonValueKind.Object||row.EnumerateObject().Count()!=5||
                !row.TryGetProperty("Reviewed",out var reviewed)||reviewed.ValueKind!=JsonValueKind.True||
                Text(row,"Method")!="reviewed_dictionary")throw new InvalidDataException("Unreviewed pack");
            var game=Text(row,"Game");var source=Text(row,"English");var arabic=Text(row,"Arabic");
            if(game is null||source is null||arabic is null)throw new InvalidDataException("Invalid shared reviewed row");
            // Malicious, personally identifying, oversized or untranslatable
            // content is never used even when a remote row claims approval.
            if(SharedDialogueMemory.Candidate(game,source,arabic) is not {} allowed)continue;
            var key=Key(allowed.Game,allowed.Source);
            if(result.TryGetValue(key,out var prior)&&prior!=allowed.Arabic)throw new InvalidDataException("Conflicting reviewed rows");
            result[key]=allowed.Arabic;
        }
        if(rows==0||result.Count==0)throw new InvalidDataException("Empty shared reviewed pack");
        return result;
    }
    private static string? Text(JsonElement row,string name)=>row.TryGetProperty(name,out var value)&&value.ValueKind==JsonValueKind.String?value.GetString():null;
    private void Initialize()
    {
        if(initialized)return;initialized=true;
        try
        {
            if(!File.Exists(path)||new FileInfo(path).Length>4_000_000)return;
            pairs=ParseReviewed(File.ReadAllText(path));
            checkedAt=File.GetLastWriteTimeUtc(path);
            status=$"ذاكرة Dex المراجعة: {pairs.Count} تصحيحًا محفوظًا.";
        }
        catch(Exception error)when(error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException){}
    }
    public string? Find(string game,string source)
    {
        lock(gate){Initialize();return pairs.GetValueOrDefault(Key(game,source));}
    }
    public async Task<string> RefreshAsync(bool automatic,bool force=false)
    {
        lock(gate)
        {
            Initialize();
            if(refreshing||!force&&(!automatic||DateTime.UtcNow-checkedAt<TimeSpan.FromHours(12)))return status;
            refreshing=true;checkedAt=DateTime.UtcNow;
        }
        try
        {
            var raw=await transport.GetReviewedPackAsync().ConfigureAwait(false);
            if(raw is null){lock(gate)return status="خادم المراجعة غير جاهز؛ التصحيحات المحلية باقية.";}
            var updated=ParseReviewed(raw);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Never persist raw rows rejected by the client. Retain reviewed
            // provenance on the sanitized local cache for the next startup.
            var sanitized=string.Join("\n",updated.Select(row=>{
                var n=row.Key.IndexOf('\n');string game=row.Key[..n],source=row.Key[(n+1)..];
                return JsonSerializer.Serialize(new{Game=game,English=source,Arabic=row.Value,Method="reviewed_dictionary",Reviewed=true},new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
            }))+"\n";
            if(Encoding.UTF8.GetByteCount(sanitized)>4_000_000)throw new InvalidDataException("Reviewed cache too large");
            await File.WriteAllTextAsync(path+".tmp",sanitized).ConfigureAwait(false);
            File.Move(path+".tmp",path,true);
            lock(gate){pairs=updated;return status=$"ذاكرة Dex المراجعة: {updated.Count} تصحيحًا.";}
        }
        catch(Exception error)when(error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {lock(gate)return status="لم تُقبل حزمة Dex المشتركة؛ التصحيحات المحلية محفوظة.";}
        finally{lock(gate)refreshing=false;}
    }
}
