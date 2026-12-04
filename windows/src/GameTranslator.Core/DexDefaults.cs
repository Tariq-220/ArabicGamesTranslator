// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;
/// <summary>The approved public layout contains only portable reading/appearance settings.</summary>
public static class DexDefaults {
 public static ReadingLayout Layout {get{using var stream=typeof(DexDefaults).Assembly.GetManifestResourceStream("default-reading-layout.json")??throw new InvalidOperationException("Approved Dex layout missing");using var reader=new StreamReader(stream);return ReadingLayout.Import(reader.ReadToEnd());}}
}
