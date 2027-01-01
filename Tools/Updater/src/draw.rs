//! Draws a view into pixels, without any help of a graphics card, so it looks the same on every computer.
use crate::view::{Action, View};
use ab_glyph::{point, Font, FontRef, ScaleFont};
use tiny_skia::*;

pub const WIDTH: f32 = 960.0;
pub const HEIGHT: f32 = 600.0;
const LEFT: f32 = 48.0;
const RIGHT: f32 = WIDTH - 40.0;

// Cabin light. The game and both launchers share these sRGB values.
const HULL: [u8; 3] = rgb(0x101C25);
const PORCELAIN: [u8; 3] = rgb(0xF5F3EB);
const RAIN: [u8; 3] = rgb(0xA9BEC8);
const SOUNDING: [u8; 3] = rgb(0x88DBDC);
const CABIN: [u8; 3] = rgb(0xFFC47D);
const FLARE: [u8; 3] = rgb(0xFF8269);

const fn rgb(n: u32) -> [u8; 3] { [(n >> 16) as u8, (n >> 8) as u8, n as u8] }

fn over_hull(colour: [u8; 3], percent: u16) -> [u8; 3] {
    std::array::from_fn(|i| ((HULL[i] as u16 * (100 - percent) + colour[i] as u16 * percent + 50) / 100) as u8)
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Spot { pub action: Action, pub x: f32, pub y: f32, pub w: f32, pub h: f32 }
impl Spot { pub fn holds(&self, x: f32, y: f32) -> bool { x >= self.x && y >= self.y && x < self.x + self.w && y < self.y + self.h } }

/// Where the hand is: which spot is under the pointer, pressed, or chosen with the keyboard.
#[derive(Clone, Copy, Default, PartialEq)]
pub struct Hand { pub over: Option<Action>, pub down: bool, pub keyed: Option<Action> }

pub struct Painter { plain: FontRef<'static>, strong: FontRef<'static>, picture: Pixmap, ground: Option<Pixmap> }

impl Default for Painter { fn default() -> Self { Self::new() } }

impl Painter {
    pub fn new() -> Painter {
        let mut reader = zune_jpeg::JpegDecoder::new(include_bytes!("../assets/Sand.jpg").as_slice());
        let rgb = reader.decode().expect("the picture is part of the program");
        let (w, h) = reader.dimensions().unwrap();
        let mut picture = Pixmap::new(w as u32, h as u32).unwrap();
        for (to, from) in picture.data_mut().chunks_exact_mut(4).zip(rgb.chunks_exact(3)) { to[..3].copy_from_slice(from); to[3] = 255; }
        Painter {
            plain: FontRef::try_from_slice(include_bytes!("../assets/Inter-Regular.ttf")).unwrap(),
            strong: FontRef::try_from_slice(include_bytes!("../assets/Inter-SemiBold.ttf")).unwrap(),
            picture, ground: None,
        }
    }

    /// Picture, shade and name never change, so they are drawn once for each window size.
    fn ground(&mut self, w: u32, h: u32) -> Pixmap {
        if let Some(ground) = self.ground.as_ref().filter(|g| (g.width(), g.height()) == (w, h)) { return ground.clone(); }
        let mut map = Pixmap::new(w, h).unwrap();
        let s = w as f32 / WIDTH;
        let (pw, ph) = (self.picture.width() as f32, self.picture.height() as f32);
        let fit = (w as f32 / pw).max(h as f32 / ph);
        shrink(&self.picture, &mut map, fit);
        let shade = |map: &mut Pixmap, y0: f32, y1: f32, a0: u8, a1: u8| {
            let stops = vec![GradientStop::new(0.0, Color::from_rgba8(HULL[0], HULL[1], HULL[2], a0)), GradientStop::new(1.0, Color::from_rgba8(HULL[0], HULL[1], HULL[2], a1))];
            let paint = Paint { shader: LinearGradient::new(Point::from_xy(0.0, y0 * s), Point::from_xy(0.0, y1 * s), stops, SpreadMode::Pad, Transform::identity()).unwrap(), ..Paint::default() };
            map.fill_rect(Rect::from_xywh(0.0, y0 * s, w as f32, (y1 - y0) * s).unwrap(), &paint, Transform::identity(), None);
        };
        shade(&mut map, 0.0, 170.0, 155, 0);
        // Start the dark part of the gradient above the first line of a two-line warning.
        shade(&mut map, 300.0, 380.0, 0, 166);
        shade(&mut map, 380.0, HEIGHT, 166, 237);
        // The two masters share a 64-unit grid. The name begins at (84, 16).
        let scale = 0.75 * s;
        for (bytes, x, y) in [(include_bytes!("../assets/Mark.png").as_slice(), 0.0, 0.0),
                              (include_bytes!("../assets/Name.png").as_slice(), 84.0, 16.0)] {
            let image = Pixmap::decode_png(bytes).unwrap();
            let transform = Transform::from_scale(s / 2.0, s / 2.0).post_translate(LEFT * s + x * scale, 38.0 * s + y * scale);
            map.draw_pixmap(0, 0, image.as_ref(), &PixmapPaint { quality: FilterQuality::Bicubic, ..PixmapPaint::default() }, transform, None);
        }
        self.ground = Some(map.clone());
        map
    }

    pub fn paint(&mut self, view: &View, hand: Hand, w: u32, h: u32) -> (Pixmap, Vec<Spot>) {
        let s = w as f32 / WIDTH;
        let mut map = self.ground(w, h);
        let mut spots = Vec::new();

        if let Some((title, lines)) = view.notes.as_ref().filter(|n| !n.1.is_empty()) {
            let (x, y, wide) = (630.0, 40.0, RIGHT - 630.0);
            // Leave room above the status message for the count of hidden changes.
            let mut wrapped = Vec::new();
            let mut high = 78.0;
            for note in lines.iter().take(8) {
                let parts = self.wrap(note, 14.0, wide - 50.0);
                let height = parts.len() as f32 * 19.0 + 7.0;
                let footer = if wrapped.len() + 1 < lines.len() { 26.0 } else { 0.0 };
                if y + high + height + footer > 400.0 { break; }
                high += height;
                wrapped.push(parts);
            }
            let more = lines.len() - wrapped.len();
            if more > 0 { high += 26.0; }
            slab(&mut map, s, x, y, wide, high, 8.0, HULL, 237);
            self.text(&mut map, s, "What's new", x + 18.0, y + 29.0, 13.0, true, RAIN, 255);
            self.text(&mut map, s, title, x + 18.0, y + 53.0, 16.0, true, SOUNDING, 255);
            let mut line = y + 80.0;
            for note in &wrapped {
                disc(&mut map, s, x + 21.0, line - 4.6, 1.9, SOUNDING);
                for part in note { self.text(&mut map, s, part, x + 32.0, line, 14.0, false, PORCELAIN, 255); line += 19.0; }
                line += 7.0;
            }
            if more > 0 {
                self.text(&mut map, s, &format!("{more} more in the game menu"), x + 18.0, line, 14.0, true, SOUNDING, 255);
            }
        }

        let lines = self.wrap(&view.line, 17.0, 860.0);
        let top = 478.0 - lines.iter().filter(|l| !l.is_empty()).count() as f32 * 25.0;
        self.text(&mut map, s, &view.heading, LEFT, top - 14.0, 36.0, true, PORCELAIN, 255);
        let status = if view.worry { FLARE } else if view.large.is_some() { SOUNDING } else { PORCELAIN };
        for (i, part) in lines.iter().enumerate() {
            self.text(&mut map, s, part, LEFT, top + 18.0 + i as f32 * 25.0, 17.0, false, status, 255);
        }

        let (y, high) = (490.0, 66.0);
        let mut x = LEFT;
        if let Some(f) = view.large {
            let wide = 480.0;
            slab(&mut map, s, x, y, wide, high, 8.0, HULL, 237);
            if f > 0.0 {
                let mut clip = Mask::new(w, h).unwrap();
                clip.fill_path(&PathBuilder::from_rect(Rect::from_xywh(x * s, y * s, (wide * f).max(1.0) * s, high * s).unwrap()), FillRule::Winding, true, Transform::identity());
                fill(&mut map, &round(x * s, y * s, wide * s, high * s, 8.0 * s), SOUNDING, 255, Some(&clip));
            }
            let text = format!("{}%", (f * 100.0).floor() as u32);
            let at = x + (wide - self.width(&text, 24.0, true)) / 2.0;
            // Dark on the filled part, light on the rest.
            self.split(&mut map, s, &text, at, y + 42.0, 24.0, x + wide * f);
        }
        if let Some((label, action)) = &view.main {
            let wide = (self.width(label, 25.0, true) + 80.0).max(260.0);
            let over = hand.over == Some(*action);
            let tone = if over && hand.down { over_hull(CABIN, 85) } else if over { PORCELAIN } else { CABIN };
            slab(&mut map, s, x, y, wide, high, 8.0, tone, 255);
            if hand.keyed == Some(*action) { outline(&mut map, s, x - 4.0, y - 4.0, wide + 8.0, high + 8.0, 11.0, CABIN); }
            let at = x + (wide - self.width(label, 25.0, true)) / 2.0;
            self.text(&mut map, s, label, at, y + 42.0, 25.0, true, HULL, 255);
            spots.push(Spot { action: *action, x, y, w: wide, h: high });
            x += wide + 20.0;
        }
        if let Some((label, action)) = &view.second {
            let wide = self.width(label, 18.0, true) + 48.0;
            let over = hand.over == Some(*action);
            let destructive = *action == Action::Remove;
            let accent = if destructive { FLARE } else { CABIN };
            let focused = over || hand.keyed == Some(*action);
            slab(&mut map, s, x, y, wide, high, 8.0, if focused { over_hull(accent, 12) } else { HULL }, 255);
            outline(&mut map, s, x, y, wide, high, 8.0, if focused || destructive { accent } else { RAIN });
            self.text(&mut map, s, label, x + 24.0, y + 40.0, 18.0, true, if destructive { FLARE } else { PORCELAIN }, 255);
            spots.push(Spot { action: *action, x, y, w: wide, h: high });
        }
        if let Some((f, text)) = &view.small {
            let wide = 460.0;
            self.text(&mut map, s, text, x + 4.0, y + 27.0, 15.0, false, SOUNDING, 255);
            slab(&mut map, s, x + 4.0, y + 41.0, wide, 6.0, 3.0, RAIN, 60);
            if *f > 0.0 { slab(&mut map, s, x + 4.0, y + 41.0, (wide * f).max(6.0), 6.0, 3.0, SOUNDING, 255); }
        }
        let mut right = RIGHT;
        for (label, action) in view.links.iter().rev() {
            let wide = self.width(label, 14.0, false);
            let lit = hand.over == Some(*action) || hand.keyed == Some(*action);
            let at = right - wide;
            let ink = if lit { CABIN } else { RAIN };
            self.text(&mut map, s, label, at, 581.0, 14.0, false, ink, 255);
            stroke(&mut map, s, at, 585.5, right, 585.5, 1.0, ink);
            spots.push(Spot { action: *action, x: at - 10.0, y: 562.0, w: wide + 20.0, h: 32.0 });
            right = at - 30.0;
        }
        // Keep Play first in keyboard order. The account sits beneath the wordmark.
        if let Some((text, action)) = &view.account {
            let mut label = text.clone();
            while self.width(&label, 15.0, true) > 380.0 { label.pop(); }
            let width = self.text(&mut map, s, &label, LEFT, 121.0, 15.0, true, PORCELAIN, 255);
            let mut x = if label.is_empty() { LEFT } else { LEFT + width + 20.0 };
            let sign_out = (*action == Some(Action::ChooseName)).then_some(Action::SignOut);
            for action in [*action, sign_out].into_iter().flatten() {
                let link = match action {
                    Action::SignIn => "Sign in",
                    Action::ChooseName => "Choose a name",
                    _ => "Sign out",
                };
                let ink = if hand.over == Some(action) || hand.keyed == Some(action) { CABIN } else { SOUNDING };
                let w = self.text(&mut map, s, link, x, 121.0, 15.0, true, ink, 255);
                stroke(&mut map, s, x, 125.5, x + w, 125.5, 1.0, ink);
                spots.push(Spot { action, x: x - 10.0, y: 100.0, w: w + 20.0, h: 34.0 });
                x += w + 20.0;
            }
        }
        (map, spots)
    }

    fn width(&self, text: &str, size: f32, strong: bool) -> f32 {
        let font = (if strong { &self.strong } else { &self.plain }).as_scaled(size * 1.21);
        let mut last = None;
        text.chars().map(|c| { let id = font.glyph_id(c); let k = last.map_or(0.0, |l| font.kern(l, id)); last = Some(id); font.h_advance(id) + k }).sum()
    }
    fn wrap(&self, text: &str, size: f32, wide: f32) -> Vec<String> {
        let mut lines = vec![String::new()];
        for word in text.split_whitespace() {
            let line = lines.last_mut().unwrap();
            let longer = if line.is_empty() { word.to_string() } else { format!("{line} {word}") };
            if line.is_empty() || self.width(&longer, size, false) <= wide { *line = longer; } else { lines.push(word.into()); }
        }
        lines
    }
    #[allow(clippy::too_many_arguments)]
    fn text(&self, map: &mut Pixmap, s: f32, text: &str, x: f32, y: f32, size: f32, strong: bool, colour: [u8; 3], alpha: u8) -> f32 {
        self.letters(map, s, text, x, y, size, strong, |_| colour, alpha);
        self.width(text, size, strong)
    }
    #[allow(clippy::too_many_arguments)]
    fn split(&self, map: &mut Pixmap, s: f32, text: &str, x: f32, y: f32, size: f32, edge: f32) {
        self.letters(map, s, text, x, y, size, true, |px| if (px as f32) < edge * s { HULL } else { PORCELAIN }, 255);
    }
    #[allow(clippy::too_many_arguments)]
    fn letters(&self, map: &mut Pixmap, s: f32, text: &str, x: f32, y: f32, size: f32, strong: bool, colour: impl Fn(i32) -> [u8; 3], alpha: u8) {
        let face = if strong { &self.strong } else { &self.plain };
        let font = face.as_scaled(size * 1.21 * s);
        let (w, h) = (map.width() as i32, map.height() as i32);
        let data = map.data_mut();
        let (mut at, mut last) = (x * s, None);
        for c in text.chars() {
            let id = font.glyph_id(c);
            at += last.map_or(0.0, |l| font.kern(l, id));
            last = Some(id);
            if let Some(shape) = font.outline_glyph(id.with_scale_and_position(font.scale(), point(at, (y * s).round()))) {
                let bounds = shape.px_bounds();
                shape.draw(|gx, gy, cover| {
                    let (px, py) = (bounds.min.x as i32 + gx as i32, bounds.min.y as i32 + gy as i32);
                    if px < 0 || py < 0 || px >= w || py >= h { return; }
                    let i = ((py * w + px) * 4) as usize;
                    let a = cover.min(1.0) * alpha as f32 / 255.0;
                    for (to, &from) in data[i..i + 3].iter_mut().zip(&colour(px)) { *to = (*to as f32 + (from as f32 - *to as f32) * a + 0.5) as u8; }
                });
            }
            at += font.h_advance(id);
        }
    }
}

/// Averages the pixels that fall on one, which stays sharp and still. Enlarging falls back to the nearest four.
fn shrink(from: &Pixmap, to: &mut Pixmap, fit: f32) {
    let ox = (from.width() as f32 - to.width() as f32 / fit) / 2.0;
    let oy = (from.height() as f32 - to.height() as f32 / fit) / 2.0;
    to.draw_pixmap(0, 0, from.as_ref(), &PixmapPaint { quality: FilterQuality::Bicubic, ..PixmapPaint::default() }, Transform::from_translate(-ox, -oy).post_scale(fit, fit), None);
    if fit < 0.75 {
        let (w, step) = (from.width() as usize, 1.0 / fit);
        let (tw, th) = (to.width() as usize, to.height() as usize);
        let data = to.data_mut();
        for y in 0..th { for x in 0..tw {
            let (x0, y0) = ((ox + x as f32 * step).max(0.0) as usize, (oy + y as f32 * step).max(0.0) as usize);
            let (x1, y1) = (((ox + (x + 1) as f32 * step).ceil() as usize).min(w), ((oy + (y + 1) as f32 * step).ceil() as usize).min(from.height() as usize));
            let (mut sum, mut n) = ([0u32; 3], 0u32);
            for yy in y0..y1.max(y0 + 1) { for xx in x0..x1.max(x0 + 1) { let i = (yy * w + xx) * 4; for c in 0..3 { sum[c] += from.data()[i + c] as u32; } n += 1; } }
            for c in 0..3 { data[(y * tw + x) * 4 + c] = (sum[c] / n) as u8; }
        } }
    }
}

fn colour(c: [u8; 3], alpha: u8) -> Paint<'static> { let mut p = Paint::default(); p.set_color_rgba8(c[0], c[1], c[2], alpha); p }
fn fill(map: &mut Pixmap, path: &Path, c: [u8; 3], alpha: u8, clip: Option<&Mask>) { map.fill_path(path, &colour(c, alpha), FillRule::Winding, Transform::identity(), clip); }
fn round(x: f32, y: f32, w: f32, h: f32, r: f32) -> Path {
    let r = r.min(w / 2.0).min(h / 2.0);
    let k = r * 0.4477;
    let mut p = PathBuilder::new();
    p.move_to(x + r, y); p.line_to(x + w - r, y); p.cubic_to(x + w - k, y, x + w, y + k, x + w, y + r);
    p.line_to(x + w, y + h - r); p.cubic_to(x + w, y + h - k, x + w - k, y + h, x + w - r, y + h);
    p.line_to(x + r, y + h); p.cubic_to(x + k, y + h, x, y + h - k, x, y + h - r);
    p.line_to(x, y + r); p.cubic_to(x, y + k, x + k, y, x + r, y);
    p.close(); p.finish().unwrap()
}
#[allow(clippy::too_many_arguments)]
fn slab(map: &mut Pixmap, s: f32, x: f32, y: f32, w: f32, h: f32, r: f32, c: [u8; 3], alpha: u8) { fill(map, &round(x * s, y * s, w * s, h * s, r * s), c, alpha, None); }
#[allow(clippy::too_many_arguments)]
fn outline(map: &mut Pixmap, s: f32, x: f32, y: f32, w: f32, h: f32, r: f32, c: [u8; 3]) {
    map.stroke_path(&round(x * s, y * s, w * s, h * s, r * s), &colour(c, 255), &Stroke { width: 1.5 * s, ..Stroke::default() }, Transform::identity(), None);
}
fn disc(map: &mut Pixmap, s: f32, x: f32, y: f32, r: f32, c: [u8; 3]) { fill(map, &PathBuilder::from_circle(x * s, y * s, r * s).unwrap(), c, 255, None); }
#[allow(clippy::too_many_arguments)]
fn stroke(map: &mut Pixmap, s: f32, ax: f32, ay: f32, bx: f32, by: f32, width: f32, c: [u8; 3]) {
    let mut p = PathBuilder::new(); p.move_to(ax * s, ay * s); p.line_to(bx * s, by * s);
    map.stroke_path(&p.finish().unwrap(), &colour(c, 255), &Stroke { width: width * s, ..Stroke::default() }, Transform::identity(), None);
}

#[cfg(test)]
mod tests {
    use super::*;

    fn contrast(a: [u8; 3], b: [u8; 3]) -> f32 {
        let luminance = |rgb: [u8; 3]| {
            let [r, g, b] = rgb.map(|byte| {
                let c = byte as f32 / 255.0;
                if c <= 0.04045 { c / 12.92 } else { ((c + 0.055) / 1.055).powf(2.4) }
            });
            0.2126 * r + 0.7152 * g + 0.0722 * b + 0.05
        };
        let (a, b) = (luminance(a), luminance(b));
        a.max(b) / a.min(b)
    }

    #[test]
    fn text_stays_legible_on_the_photograph() {
        let mut painter = Painter::new();
        for scale in [1, 2] {
            let image = painter.ground(960 * scale, 600 * scale);
            // Enclose the full line of text, including the brightest dunes under the longest warnings.
            let minimum = |ink, left, top, right, bottom| {
                let mut least = f32::MAX;
                for y in top * scale..bottom * scale {
                    for x in left * scale..right * scale {
                        let p = image.pixel(x, y).unwrap();
                        least = least.min(contrast(ink, [p.red(), p.green(), p.blue()]));
                    }
                }
                least
            };
            let ratios = [
                minimum(PORCELAIN, 111, 76, 396, 80), // Sky just below the pre-rendered wordmark.
                minimum(PORCELAIN, 48, 378, 610, 464),
                minimum(FLARE, 48, 426, 907, 476),
                minimum(SOUNDING, 48, 426, 907, 476),
                minimum(SOUNDING, 332, 500, 920, 521),
                minimum(RAIN, 350, 566, 920, 586),
            ];
            println!("Contrast at {scale}x for logo, heading, warning, download, update and links: {ratios:.2?}");
            assert!(ratios.iter().all(|r| *r >= 4.5), "scale {scale}, text contrast {ratios:?}");
        }
    }

    #[test]
    fn button_states_keep_dark_ink_and_the_same_click_target() {
        let mut painter = Painter::new();
        let view = View { main: Some(("Play".into(), Action::Play)), ..View::default() };
        let over = Hand { over: Some(Action::Play), ..Hand::default() };
        let mut target = None;
        for (hand, tone) in [(Hand::default(), CABIN), (over, PORCELAIN), (Hand { down: true, ..over }, over_hull(CABIN, 85))] {
            let (map, spots) = painter.paint(&view, hand, 960, 600);
            assert_eq!(spots.len(), 1);
            assert_eq!(spots[0], *target.get_or_insert(spots[0]));
            let face = map.pixel(64, 520).unwrap();
            assert_eq!([face.red(), face.green(), face.blue()], tone);
            let ink = (498..548).any(|y| (130..225).any(|x| {
                let p = map.pixel(x, y).unwrap();
                [p.red(), p.green(), p.blue()] == HULL
            }));
            assert!(ink && contrast(HULL, tone) >= 4.5);
        }
        assert!(contrast(FLARE, over_hull(FLARE, 12)) >= 4.5);
    }
}
