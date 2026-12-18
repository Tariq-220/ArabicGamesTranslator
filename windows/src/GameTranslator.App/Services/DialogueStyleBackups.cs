// SPDX-License-Identifier: AGPL-3.0-only
using System.IO;
using System.Text.Json;
using GameTranslator.Core;
using GameTranslator.Shell;

namespace GameTranslator.App.Services;

internal static class DialogueStyleBackups
{
    internal sealed record Option(DateTime Captured,bool Preset,DialogueStyleSnapshot Style)
    {
        public override string ToString() => $"{Captured:yyyy-MM-dd HH:mm} · {(Preset?"التنسيق المحفوظ في النسخة":"المظهر المستخدم وقت النسخ")}";
    }

    /// <summary>Read the two dialogue style values locally; never import a profile or key file.</summary>
    internal static IReadOnlyList<Option> Read()
    {
        if(Environment.GetCommandLineArgs().Contains("--render-dex-review",StringComparer.Ordinal))return [];
        string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ArabicGamesLauncher","preview-backups");
        var found=new List<Option>();
        try{
            if(!Directory.Exists(root)||Redirected(root))return [];
            foreach(string folder in Directory.GetDirectories(root).OrderDescending(StringComparer.Ordinal).Take(24)){
                var data=Path.Combine(folder,"GameTranslatorArabic");
                try{
                    if(!Directory.Exists(data)||Redirected(folder)||Redirected(data))continue;
                    string profile=Path.Combine(data,"settings-ar.json"),protectedStore=Path.Combine(data,"secure.dat");
                    var captured=Directory.GetCreationTime(folder);
                    if(Readable(protectedStore,4_000_000)&&new SecureStore(protectedStore)
                       .Load<ReadingArea>(AppController.LegacyDialogueStyleKey) is {Kind:ReadingAreaKind.Dialogue} saved)
                        found.Add(new(captured,true,DialogueStyleSnapshot.From(saved)));
                    if(Readable(profile,1_000_000)){
                        using var doc=JsonDocument.Parse(File.ReadAllText(profile));
                        if(doc.RootElement.TryGetProperty("Style",out var style)&&style.ValueKind==JsonValueKind.Object&&
                            style.Deserialize<SubtitleStyle>() is {} active)
                            found.Add(new(captured,false,new(active.FontSize,active.Background,active.Appearance??new())));
                    }
                }catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException or ArgumentException){}
            }
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
        return found.DistinctBy(x=>x.Style).ToArray();
    }

    private static bool Redirected(string directory)=>(File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0;
    private static bool Readable(string path,long limit)=>
        File.Exists(path)&&!Redirected(path)&&new FileInfo(path).Length is var length&&length>=1&&length<=limit;
}
