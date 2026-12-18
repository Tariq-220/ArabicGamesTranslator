// SPDX-License-Identifier: AGPL-3.0-only

using Velopack;

namespace GameTranslator.App;

public static class Program
{
    /// <summary>
    /// Velopack kurulum, güncelleme ve kaldırma sırasında uygulamayı kısa süreli çağırır; bu kancalar WPF başlamadan
    /// işlenip çıkılır. Normal açılışta hiçbir şey yapmadan döner.
    /// </summary>
    [STAThread]
    public static void Main(string[] args)
    {
        if(args is ["--render-dex-review",_]){
            var review=new App();review.InitializeComponent();review.Run();return;
        }
        try { VelopackApp.Build().Run(); } catch { }

        // Eğer arka planda takılı kalmış eski bir kopya varsa port 8787'yi ve TV bağlantısını kilitlemesin diye sonlandır
        try
        {
            var current = System.Diagnostics.Process.GetCurrentProcess();
            foreach (var p in System.Diagnostics.Process.GetProcessesByName("GameTranslator"))
            {
                if (p.Id != current.Id)
                {
                    try {
                        var candidate=p.MainModule?.FileName;
                        var own=current.MainModule?.FileName;
                        var managed=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ArabicGamesLauncher")+System.IO.Path.DirectorySeparatorChar;
                        if(candidate!=null&&(candidate.Equals(own,StringComparison.OrdinalIgnoreCase)||candidate.StartsWith(managed,StringComparison.OrdinalIgnoreCase)))p.Kill();
                    } catch { }
                }
            }
        }
        catch { }

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
