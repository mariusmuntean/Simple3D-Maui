import importlib.util
import tempfile
import unittest
from pathlib import Path

from PIL import Image, ImageDraw


SPEC = importlib.util.spec_from_file_location("checker", Path(__file__).with_name("check-gallery-screenshot.py"))
checker = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(checker)


class ScreenshotCheckerTests(unittest.TestCase):
    def check(self, panel=True, shape=True, shape_outside=False, bgr=False):
        # A BGR capture delivers the channels of every color reversed.
        swap = (lambda pixel: pixel[::-1]) if bgr else (lambda pixel: pixel)
        image = Image.new("RGB", (360, 720), swap((10, 9, 8)))
        draw = ImageDraw.Draw(image)
        if panel:
            draw.rectangle((20, 150, 340, 520), fill=swap((20, 12, 7)))
        if shape:
            draw.rectangle((100, 250, 250, 330) if not shape_outside else (100, 550, 250, 630),
                           fill=swap((121, 186, 255)))
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "capture.png"
            image.save(path)
            return checker.inspect(path)

    def test_gallery_drawing_passes(self):
        self.assertTrue(self.check())

    def test_bgr_capture_passes(self):
        self.assertTrue(self.check(bgr=True))

    def test_launcher_or_blank_surface_fails(self):
        self.assertFalse(self.check(panel=False, shape=False))
        self.assertFalse(self.check(shape=False))

    def test_blue_decoration_outside_panel_does_not_count_as_drawing(self):
        self.assertFalse(self.check(shape_outside=True))


if __name__ == "__main__":
    unittest.main()
