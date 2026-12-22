// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;
namespace GameTranslator.Translation;

/// <summary>Conservative privacy filter for opt-in local diagnostic and exported text.
/// It cannot identify every private word seen by OCR; capture isolation and consent are still required.</summary>
internal static class ComparisonPrivacy
{
    private static readonly Regex Secrets=new(
        @"AIza[A-Za-z0-9_-]{25,}|sk-[A-Za-z0-9_-]{20,}|(?:ghp_|github_pat_)[A-Za-z0-9_]{15,}|[\w.+-]+@[\w.-]+\.[A-Za-z]{2,}|\bBearer\s+[A-Za-z0-9_.~+/-]{6,}|\b(?:password|passcode|client_secret|access_token|refresh_token|api[_ -]?key|authorization)\s*[:=]\s*[^\s&,;]+|[?&](?:code|token|state|session|key)=[^\s&#]+|\beyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}",
        RegexOptions.Compiled|RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
    public static string Safe(string? value,int max)
    {
        if(string.IsNullOrEmpty(value))return "";
        value=value[..Math.Min(value.Length,max*2)];
        try{var redacted=Secrets.Replace(value,"[REDACTED]");return redacted[..Math.Min(max,redacted.Length)];}
        catch(RegexMatchTimeoutException){return "[REDACTED]";}
    }
    private static string? ErrorCode(string? value)
    {
        if(string.IsNullOrEmpty(value))return value;
        if(value.Length<=48&&Regex.IsMatch(value,@"^[A-Za-z][A-Za-z_-]*$")&&Safe(value,48)==value)return value;
        return "redacted_error_detail";
    }
    public static ComparisonEntry Sanitize(ComparisonEntry item)=>item with {
       Session=Safe(item.Session,100),Game=Safe(item.Game,200),Engine=Safe(item.Engine,200),
       English=Safe(item.English,2000),Arabic=Safe(item.Arabic,3000),Method=item.Method is null?null:Safe(item.Method,200),
       Edition=item.Edition is null?null:Safe(item.Edition,40),Console=item.Console is null?null:Safe(item.Console,40),
       OcrLanguage=item.OcrLanguage is null?null:Safe(item.OcrLanguage,40),Error=ErrorCode(item.Error),
       AreaId=item.AreaId is null?null:Safe(item.AreaId,80),AreaName=item.AreaName is null?null:Safe(item.AreaName,100)
    };
}
