// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Core;
using GameTranslator.Shell;
namespace GameTranslator.Shell.Tests;
public class CaptureTimingTests_082
{
 [Fact]public void SavedTimingAndTheSpeedPresetReachTheActualCaptureService(){var services=new FakeServices();using var c=AppControllerTests.Make(services:services);c.Timing=new(CaptureFps:12,PreviewFps:10,SettleMs:120);Assert.Equal(12,services.CaptureFrameRate);c.SpeedBoostEnabled=true;Assert.Equal(20,services.CaptureFrameRate);c.SpeedBoostEnabled=false;Assert.Equal(12,services.CaptureFrameRate);}
 [Fact]public void SourcePreviewAppliesSavedCadenceBeforeTheStreamStarts(){var store=new MemoryStore();store.Save("reading-timing-v1",new ReadingTiming(CaptureFps:25,PreviewFps:10,SettleMs:80));var services=new FakeServices();using var c=AppControllerTests.Make(services:services,store:store);c.Settings=c.Settings with{VideoSource=VideoSourceType.DesktopScreen};c.StartSourcePreview();Assert.Equal(25,services.CaptureFrameRate);Assert.True(services.Streams.Last().Started);Assert.Equal(80,c.Timing.SettleMs);}
 [Fact]public void PreviewCadenceDoesNotRewriteDialogueSamplingOrSavedRegions(){var services=new FakeServices();using var c=AppControllerTests.Make(services:services);var region=c.Settings.Region;c.Timing=new(CaptureFps:12,PreviewFps:30,SettleMs:95);Assert.Equal(30,services.CaptureFrameRate);Assert.Equal(12,c.Timing.CaptureFps);Assert.Equal(95,c.Timing.SettleMs);Assert.Equal(region,c.Settings.Region);}
}
