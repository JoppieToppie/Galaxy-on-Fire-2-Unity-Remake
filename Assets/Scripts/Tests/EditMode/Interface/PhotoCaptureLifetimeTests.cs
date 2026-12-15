using System;
using System.Collections;
using GoF2Remake.UI;
using NUnit.Framework;
using UnityEngine.UIElements;

namespace GoF2Remake.Tests
{
    public class PhotoCaptureLifetimeTests
    {
        bool suppressed;
        [SetUp] public void Remember() => suppressed = FpsCounter.Suppressed;
        [TearDown] public void Restore() => FpsCounter.Suppressed = suppressed;

        [Test]
        public void DisposingAPendingCaptureRestoresTheOverlayAndFps()
        {
            FpsCounter.Suppressed = false;
            var overlay = new VisualElement();
            overlay.style.visibility = Visibility.Visible;
            var tools = new PhotoTools(overlay, null);
            var capture = tools.Capture(overlay, null);
            Assert.IsTrue(capture.MoveNext()); // before waiting for/rendering a frame: no GPU readback in this test
            Assert.IsTrue(FpsCounter.Suppressed);
            Assert.AreEqual(Visibility.Hidden, overlay.style.visibility.value);
            ((IDisposable)capture).Dispose();
            Assert.IsFalse(FpsCounter.Suppressed);
            Assert.AreEqual(Visibility.Visible, overlay.style.visibility.value);
            tools.End();
        }

        [Test]
        public void LeavingPhotoModeCancelsPendingCaptureWithoutRestoringItsOldSuppressionLater()
        {
            FpsCounter.Suppressed = true; // a photo/movie mode has already hidden the counter
            var overlay = new VisualElement();
            var tools = new PhotoTools(overlay, null);
            var capture = tools.Capture(overlay, null);
            Assert.IsTrue(capture.MoveNext());
            tools.End();
            FpsCounter.Suppressed = false; // the mode's Exit after End
            Assert.IsFalse(capture.MoveNext(), "no end-of-frame capture for a closed scene");
            ((IDisposable)capture).Dispose();
            Assert.IsFalse(FpsCounter.Suppressed, "an old coroutine must not hide the counter again");
        }
    }
}
