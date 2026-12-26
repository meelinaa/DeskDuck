"""Draws the pixel art characters and the application icon of DeskDuck.

All pictures are original work made of simple shapes, so they can be used freely in this project.
Needs Python 3 and Pillow. Run from the repository root:

    python eng/characters/draw.py
"""
from pathlib import Path

from PIL import Image, ImageDraw

SIZE = 40  # The drawing grid in pixels.
SCALE = 5  # 40 * 5 = 200 pixels, sharp enough for 400 % display scaling.
OUTLINE = (52, 40, 49, 255)
WHITE = (255, 255, 255, 255)
BLACK = (40, 34, 46, 255)

ROOT = Path(__file__).resolve().parents[2]
ASSETS = ROOT / "src/DeskDuck.Desktop/Assets"


def rgb(value):
    return tuple(int(value[i:i + 2], 16) for i in (0, 2, 4)) + (255,)


class Canvas:
    """A small drawing area without smoothing."""

    def __init__(self):
        self.image = Image.new("RGBA", (SIZE, SIZE))
        self.draw = ImageDraw.Draw(self.image)

    def oval(self, x1, y1, x2, y2, color):
        self.draw.ellipse((x1, y1, x2, y2), fill=color)

    def box(self, x1, y1, x2, y2, color):
        self.draw.rectangle((x1, y1, x2, y2), fill=color)

    def shape(self, points, color):
        self.draw.polygon(points, fill=color)

    def line(self, points, color, width=1):
        self.draw.line(points, fill=color, width=width)

    def dot(self, x, y, color):
        if 0 <= x < SIZE and 0 <= y < SIZE:
            self.image.putpixel((int(x), int(y)), color)

    def eye(self, x, y, closed=False, wide=False):
        """Draws an eye with its top left corner at the given point."""
        if closed:
            self.box(x - 1, y + 1, x + 1, y + 1, BLACK)
            return
        if wide:
            self.oval(x - 1, y - 1, x + 2, y + 3, WHITE)
        self.box(x, y, x + 1, y + 2, BLACK)
        self.dot(x, y, WHITE)

    def shade(self, colors):
        """Makes the lower edge of each color darker, which gives the body some volume."""
        source = self.image.copy()
        for y in range(SIZE):
            for x in range(SIZE):
                color = source.getpixel((x, y))
                if color not in colors:
                    continue
                below = source.getpixel((x, y + 2)) if y + 2 < SIZE else (0, 0, 0, 0)
                if below[3] == 0:
                    self.dot(x, y, colors[color])

    def outlined(self):
        """Returns the picture with a dark outline around everything that was drawn."""
        source = self.image
        result = source.copy()
        for y in range(SIZE):
            for x in range(SIZE):
                if source.getpixel((x, y))[3]:
                    continue
                for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    nx, ny = x + dx, y + dy
                    if 0 <= nx < SIZE and 0 <= ny < SIZE and source.getpixel((nx, ny))[3]:
                        result.putpixel((x, y), OUTLINE)
                        break
        return result


def steps(frame):
    """Returns the offsets of two legs: (x, lift) for each."""
    return (((2, 0), (-2, 1)), ((0, 0), (0, 2)), ((-2, 1), (2, 0)), ((0, 2), (0, 0)))[frame % 4]


def duck(pose, frame):
    c = Canvas()
    body, dark, wing, beak = rgb("FFD84D"), rgb("F0B429"), rgb("F7C331"), rgb("F58A2C")
    bob = frame % 2 if pose == "walk" else 0
    blink = pose == "idle" and frame == 5
    swing = (-1, 0, 1, 0)[frame % 4]

    if pose == "walk":
        for (dx, lift), x in zip(steps(frame), (15, 20)):
            c.box(x + dx, 31, x + dx, 36 - lift, beak)
            c.box(x + dx, 36 - lift, x + dx + 3, 37 - lift, beak)
    elif pose == "held":
        for x in (15, 20):
            c.line([(x, 31), (x + swing, 36)], beak)
            c.box(x + swing - 1, 36, x + swing + 1, 37, beak)
    else:
        c.box(16, 36, 21, 37, beak)
        c.box(23, 36, 27, 37, beak)

    top = (2 if pose == "idle" else 0) + bob
    c.shape([(4, 17 + top), (11, 20 + top), (9, 27 + top)], body)
    c.oval(7, 17 + top, 28, 33 + top, body)
    c.oval(18, 4 + top, 31, 18 + top, body)
    c.box(21, 14 + top, 28, 21 + top, body)
    c.shade({body: dark})
    if pose == "held":
        lift = frame % 2 * 2
        c.shape([(11, 23), (19, 22), (9, 14 + lift)], wing)
    else:
        c.oval(11, 21 + top, 20, 28 + top, wing)
        c.line([(12, 27 + top), (19, 27 + top)], dark)
    c.box(31, 10 + top, 35, 12 + top, beak)
    c.box(31, 13 + top, 34, 13 + top, rgb("D96F1E"))
    c.eye(26, 8 + top, blink, pose == "held")
    c.dot(25, 13 + top, rgb("FFB0A0"))
    c.dot(26, 13 + top, rgb("FFB0A0"))
    return c.outlined()


def four_legs(pose, frame, colors, ears, tail, muzzle, head_drop=0):
    """Draws the common parts of cat, dog and rabbit."""
    c = Canvas()
    body, dark = colors
    blink = pose == "idle" and frame == 5
    swing = (-1, 0, 1, 0)[frame % 4]

    if pose == "idle":
        tail(c, 12, 33, frame)
        c.oval(11, 18, 28, 37, body)
        c.oval(8, 26, 20, 37, body)
        c.box(22, 27, 24, 37, body)
        c.box(26, 28, 27, 37, body)
        head_x, head_y = 17, 5
    elif pose == "walk":
        bob = frame % 2
        tail(c, 8, 24 + bob, frame)
        for (dx, lift), x in zip(steps(frame), (10, 13)):
            c.box(x + dx, 28, x + dx + 2, 37 - lift, body if x == 13 else dark)
        for (dx, lift), x in zip(steps(frame + 2), (21, 24)):
            c.box(x + dx, 28, x + dx + 2, 37 - lift, body if x == 24 else dark)
        c.oval(7, 19 + bob, 29, 32 + bob, body)
        head_x, head_y = 21, 8 + bob
    else:
        tail(c, 14, 34, frame)
        for x in (13, 22):
            c.line([(x, 28), (x + swing, 36)], body, 3)
        c.oval(11, 15, 26, 33, body)
        for x in (12, 24):
            c.line([(x, 20), (x - swing, 27)], body, 3)
        head_x, head_y = 12, 4

    head_y += head_drop
    ears(c, head_x, head_y, body, dark)
    c.oval(head_x, head_y, head_x + 14, head_y + 13, body)
    c.shade({body: dark})
    side = pose != "held"
    muzzle(c, head_x, head_y, side)
    if side:
        c.eye(head_x + 9, head_y + 5, blink)
    else:
        c.eye(head_x + 3, head_y + 5, wide=True)
        c.eye(head_x + 10, head_y + 5, wide=True)
    return c.outlined()


def cat(pose, frame):
    body, dark, pink = rgb("F2A65A"), rgb("D9843B"), rgb("F7B7B2")

    def ears(c, x, y, main, _):
        for left in (x, x + 8):
            c.shape([(left, y + 5), (left + 1, y - 4), (left + 6, y + 2)], main)
            c.shape([(left + 2, y + 2), (left + 2, y - 1), (left + 4, y + 1)], pink)

    def tail(c, x, y, number):
        up = (0, 1, 2, 1)[number % 4]
        c.line([(x, y), (x - 5, y - 4), (x - 5, y - 10 - up), (x - 3, y - 12 - up)], body, 3)
        c.line([(x - 5, y - 9 - up), (x - 3, y - 12 - up)], dark, 2)

    def muzzle(c, x, y, side):
        for offset in (5, 7, 9):
            c.line([(x + offset, y), (x + offset, y + 2)], dark)
        nose = x + 13 if side else x + 7
        c.dot(nose, y + 8, pink)
        c.dot(nose - 1, y + 8, pink)
        c.line([(nose - 2, y + 10), (nose, y + 10)], OUTLINE)

    return four_legs(pose, frame, (body, dark), ears, tail, muzzle)


def dog(pose, frame):
    body, dark, ear, cream = rgb("E8D2AE"), rgb("CBAE80"), rgb("8A5A3C"), rgb("FFF4DF")

    def ears(c, x, y, *_):
        pass

    def tail(c, x, y, number):
        wag = (-2, 0, 2, 0)[number % 4]
        c.line([(x + 1, y), (x - 4, y - 5), (x - 5 + wag, y - 9)], ear, 3)

    def muzzle(c, x, y, side):
        if side:
            c.oval(x + 9, y + 6, x + 18, y + 12, cream)
            c.box(x + 16, y + 6, x + 18, y + 7, BLACK)
            c.box(x + 13, y + 12, x + 14, y + 14, rgb("F27C8A"))
            c.oval(x + 1, y + 1, x + 6, y + 13, ear)
        else:
            c.oval(x + 3, y + 7, x + 11, y + 13, cream)
            c.box(x + 6, y + 7, x + 8, y + 8, BLACK)
            c.oval(x - 2, y + 1, x + 2, y + 12, ear)
            c.oval(x + 12, y + 1, x + 16, y + 12, ear)

    return four_legs(pose, frame, (body, dark), ears, tail, muzzle)


def rabbit(pose, frame):
    body, dark, pink = rgb("F3F0F5"), rgb("CFC7DA"), rgb("F5A9B8")

    def ears(c, x, y, main, _):
        bend = frame % 2 if pose == "walk" else 0
        for left in (x + 2, x + 8):
            c.oval(left - bend, y - 8, left + 4 - bend, y + 5, main)
            c.line([(left + 2 - bend, y - 5), (left + 2 - bend, y + 1)], pink, 1)

    def tail(c, x, y, _):
        c.oval(x - 4, y - 4, x + 2, y + 2, body)

    def muzzle(c, x, y, side):
        nose = x + 13 if side else x + 7
        c.dot(nose, y + 8, pink)
        c.dot(nose - 1, y + 8, pink)
        c.dot(nose - 1, y + 10, OUTLINE)
        c.dot(x + 8 if side else x + 2, y + 10, pink)
        if not side:
            c.dot(x + 12, y + 10, pink)

    # The ears need more room at the top, so the head is lower when the rabbit sits or is held.
    head_drop = 0 if pose == "walk" else 5
    return four_legs(pose, frame, (body, dark), ears, tail, muzzle, head_drop)


def penguin(pose, frame):
    c = Canvas()
    body, dark, belly, beak = rgb("3B4A6B"), rgb("2A3550"), rgb("F7F7F2"), rgb("F5A623")
    blink = pose == "idle" and frame == 5
    lean = (-1, 0, 1, 0)[frame % 4] if pose == "walk" else 0
    swing = (-1, 0, 1, 0)[frame % 4]

    if pose == "held":
        c.box(14 + swing, 35, 18 + swing, 37, beak)
        c.box(22 + swing, 35, 26 + swing, 37, beak)
    else:
        left, right = (2, 0) if lean < 0 else (0, 2) if lean > 0 else (0, 0)
        c.box(13, 35 - left, 18, 37 - left, beak)
        c.box(22, 35 - right, 27, 37 - right, beak)

    flap = 5 if pose == "held" and frame % 2 else 0
    c.shape([(11 + lean, 18), (12 + lean, 26), (5, 28 - flap * 2)], body)
    c.shape([(29 + lean, 18), (28 + lean, 26), (35, 28 - flap * 2)], body)
    c.oval(10 + lean, 13, 30 + lean, 36, body)
    c.oval(11 + lean, 4, 29 + lean, 21, body)
    c.shade({body: dark})
    c.oval(14 + lean, 18, 26 + lean, 35, belly)
    c.oval(13 + lean, 9, 20 + lean, 18, belly)
    c.oval(20 + lean, 9, 27 + lean, 18, belly)
    look = 1 if pose == "walk" else 0
    c.eye(16 + lean + look, 11, blink, pose == "held")
    c.eye(23 + lean + look, 11, blink, pose == "held")
    c.shape([(18 + lean + look, 15), (22 + lean + look, 15), (20 + lean + look * 2, 18)], beak)
    c.dot(15 + lean, 16, rgb("FFB0A0"))
    c.dot(25 + lean, 16, rgb("FFB0A0"))
    return c.outlined()


def frog(pose, frame):
    c = Canvas()
    body, dark, belly = rgb("7CC95E"), rgb("4F9E43"), rgb("E4F5C3")
    blink = pose == "idle" and frame == 5
    swing = (-1, 0, 1, 0)[frame % 4]
    jump = (0, 4, 7, 3)[frame % 4] if pose == "walk" else 0
    y = -jump

    if pose == "held":
        for x in (11, 28):
            c.line([(x, 26), (x + swing, 37)], body, 3)
    elif jump:
        c.line([(10, 30 + y), (5, 36 + y)], body, 4)
        c.line([(27, 30 + y), (31, 34 + y)], body, 3)
    else:
        c.oval(5, 25, 14, 37, body)
        c.oval(26, 25, 35, 37, body)
        c.box(13, 33, 16, 37, body)
        c.box(24, 33, 27, 37, body)

    breath = 1 if pose == "idle" and frame in (2, 3) else 0
    c.oval(8, 17 + y - breath, 32, 35 + y, body)
    c.oval(9, 9 + y, 18, 19 + y, body)
    c.oval(22, 9 + y, 31, 19 + y, body)
    c.shade({body: dark})
    c.oval(13, 26 + y, 27, 34 + y, belly)
    for x in (11, 24):
        if blink:
            c.box(x, 15 + y, x + 4, 15 + y, OUTLINE)
        else:
            c.oval(x, 11 + y, x + 5, 17 + y, WHITE)
            c.box(x + 2, 13 + y, x + 3, 15 + y, BLACK)
    c.line([(14, 22 + y), (17, 24 + y), (23, 24 + y), (26, 22 + y)], OUTLINE)
    c.dot(11, 21 + y, rgb("FF9E8F"))
    c.dot(29, 21 + y, rgb("FF9E8F"))
    return c.outlined()


def bubble(frame):
    """A soap bubble. It is shown while the classic duck is held."""
    size = SIZE * SCALE
    image = Image.new("RGBA", (size, size))
    draw = ImageDraw.Draw(image)
    wobble = (0, 2, 4, 2)[frame % 4]
    box = (12 + wobble, 14 - wobble // 2, size - 13 - wobble, size - 11 + wobble // 2)
    draw.ellipse(box, fill=rgb("CFEFFF"), outline=rgb("6BAFD6"), width=5)
    draw.ellipse((40, 44, size - 34, size - 34), fill=rgb("E6F7FF"))
    draw.arc((30, 32, size - 30, size - 30), 195, 265, fill=WHITE, width=10)
    draw.arc((30, 30, size - 30, size - 30), 20, 70, fill=rgb("F4C6E6"), width=7)
    draw.ellipse((62 + wobble, 56, 80 + wobble, 70), fill=WHITE)
    return image


def save_gif(path, frames, duration):
    """Saves frames as an endless GIF with a transparent background."""
    converted = []
    for frame in frames:
        alpha = frame.getchannel("A").point(lambda a: 255 if a >= 128 else 0)
        colors = frame.convert("RGB").quantize(255, dither=Image.Dither.NONE)
        colors.paste(255, mask=alpha.point(lambda a: 255 - a))
        converted.append(colors)
    path.parent.mkdir(parents=True, exist_ok=True)
    converted[0].save(
        path, save_all=True, append_images=converted[1:], duration=duration, loop=0,
        transparency=255, disposal=2, optimize=False)


def enlarge(picture, factor=SCALE):
    return picture.resize((picture.width * factor, picture.height * factor), Image.Resampling.NEAREST)


CHARACTERS = {"pixel-duck": duck, "cat": cat, "dog": dog, "rabbit": rabbit, "penguin": penguin, "frog": frog}


def draw_characters():
    for name, paint in CHARACTERS.items():
        folder = ASSETS / "Characters" / name
        # Frame 5 of the resting animation is a short blink.
        idle = [enlarge(paint("idle", i)) for i in range(6)]
        save_gif(folder / "idle.gif", idle, [700, 250, 700, 250, 900, 140])
        walk = [enlarge(paint("walk", i)) for i in range(4)]
        save_gif(folder / "walk-right.gif", walk, 130)
        mirrored = [frame.transpose(Image.Transpose.FLIP_LEFT_RIGHT) for frame in walk]
        save_gif(folder / "walk-left.gif", mirrored, 130)
        save_gif(folder / "held.gif", [enlarge(paint("held", i)) for i in range(4)], 150)
    save_gif(ASSETS / "Characters/duck/held.gif", [bubble(i) for i in range(4)], 180)


def logo(width, height, share):
    """Places the pixel duck in the middle of a transparent picture."""
    picture = duck("idle", 0)
    picture = picture.crop(picture.getbbox())
    edge = int(min(width, height) * share)
    factor = edge // max(picture.size)
    if factor * max(picture.size) >= edge * 0.75:
        picture = enlarge(picture, factor)
    else:
        # A whole factor would be too small (or zero), so this size is scaled smoothly instead.
        scale = edge / max(picture.size)
        picture = enlarge(picture, 8).resize(
            (round(picture.width * scale), round(picture.height * scale)), Image.Resampling.LANCZOS)
    result = Image.new("RGBA", (width, height))
    result.paste(picture, ((width - picture.width) // 2, (height - picture.height) // 2), picture)
    return result


def draw_logos():
    sizes = (16, 20, 24, 32, 40, 48, 64, 128, 256)
    icons = [logo(size, size, 1.0) for size in sizes]
    icons[-1].save(ASSETS / "AppIcon.ico", sizes=[(s, s) for s in sizes], append_images=icons[:-1])
    for name, width, height, share in (
            ("LockScreenLogo.scale-200", 48, 48, 1.0),
            ("SplashScreen.scale-200", 1240, 600, 0.6),
            ("Square150x150Logo.scale-200", 300, 300, 0.66),
            ("Square44x44Logo.scale-200", 88, 88, 0.95),
            ("Square44x44Logo.targetsize-24_altform-unplated", 24, 24, 1.0),
            ("StoreLogo", 50, 50, 0.95),
            ("Wide310x150Logo.scale-200", 620, 300, 0.66)):
        logo(width, height, share).save(ASSETS / f"{name}.png")


if __name__ == "__main__":
    draw_characters()
    draw_logos()
    print(f"Pictures written to {ASSETS}")
