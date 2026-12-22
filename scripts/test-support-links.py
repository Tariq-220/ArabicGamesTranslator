#!/usr/bin/env python3
"""Offline check that the help links are pinned and require an explicit click.

The Windows render-review fixture additionally opens the real help dialog and
checks both link callbacks with a fake browser delegate; no request is sent.
"""
import re
from pathlib import Path

root = Path(__file__).resolve().parents[1]
source = (root / "windows/src/GameTranslator.App/Views/XboxTestWindow.cs").read_text(encoding="utf-8")
support = source.split("internal static StackPanel BuildSupportPage(Action<string> openLink)", 1)[1].split("private void ShowActivationSteps()", 1)[0]
assert re.findall(r'const string \w+="(https://[^"]+)";', support) == [
    "https://x.com/tq_110",
    "https://github.com/Tariq-220/ArabicGamesTranslator/issues/new?template=dex-bug.yml",
]
assert re.findall(r'\(\)=>openLink\((\w+)\)', support) == ["contactUrl", "reportUrl"]
assert support.count("openLink(") == 2, "Opening the help page must not launch a link"
assert all(word not in support for word in ["HttpClient", "Process.Start", "File.", "Clipboard", "comparison.", "Export"])
assert all(text in support for text in ["بلاغات GitHub علنية", "لا ترفق مفاتيح API", "لا يرسل التطبيق أي سجل أو بيانات تلقائيًا"])
guide = source.split("private void ShowActivationSteps()", 1)[1].split("private void RefreshCloudModels()", 1)[0]
assert guide.count("OpenUrl(") == 1 and "BuildSupportPage(url=>" in guide
assert 'Tag="dex-help-support-tab"' in guide and 'guide.ShowDialog();' in guide
assert 'guideAction.Tag="dex-guide-support"' in source
print("PASS: exact public destinations, explicit click callbacks, privacy copy, and help integration")
