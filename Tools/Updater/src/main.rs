#![cfg_attr(all(windows, not(feature = "sample")), windows_subsystem = "windows")]
use launcher::{draw::*, engine::Engine, feed, net::Net, platform, starter::{self, Choice}, store::Store, trouble::{Kind, Trouble}, view::{Action, View, TITLE}};
use std::{num::NonZeroU32, rc::Rc, sync::Arc, time::{Duration, Instant}};
use winit::{application::ApplicationHandler, dpi::{LogicalSize, PhysicalPosition}, event::{ElementState, MouseButton, WindowEvent},
    event_loop::{ActiveEventLoop, ControlFlow, EventLoop}, keyboard::{Key, NamedKey}, window::{CursorIcon, Theme, Window, WindowId}};

struct App {
    engine: Arc<Engine>,
    painter: Painter,
    window: Option<(Rc<Window>, softbuffer::Surface<Rc<Window>, Rc<Window>>)>,
    spots: Vec<Spot>,
    hand: Hand,
    at: PhysicalPosition<f64>,
    shown: Option<(View, Hand, (u32, u32))>,
    was_running: bool,
    trial: Option<Trial>,
}

/// A launcher that was opened by the starter has to show that it works, from the thread of the window. See `starter`.
#[derive(Default)]
struct Trial { shown: bool, offline: bool, beat: Option<Instant>, proved: bool, eased: bool, calm: Option<Instant> }
/// So long a launcher has to live on after its work before nobody doubts it any more.
const CALM: Duration = Duration::from_secs(3);

impl App {
    fn draw(&mut self) {
        let deck = self.engine.look();
        let Some((window, surface)) = &mut self.window else { return };
        if deck.running != self.was_running {
            self.was_running = deck.running;
            // Out of the way while somebody plays, back when the game is closed.
            window.set_minimized(deck.running);
        }
        let size = window.inner_size();
        let (Some(w), Some(h)) = (NonZeroU32::new(size.width), NonZeroU32::new(size.height)) else { return };
        let state = (self.engine.view(&deck), self.hand, (size.width, size.height));
        if self.shown.as_ref() == Some(&state) { return; }
        let (map, spots) = self.painter.paint(&state.0, self.hand, size.width, size.height);
        self.spots = spots;
        if surface.resize(w, h).is_err() { return; }
        let Ok(mut buffer) = surface.buffer_mut() else { return };
        for (to, from) in buffer.iter_mut().zip(map.data().chunks_exact(4)) { *to = (from[0] as u32) << 16 | (from[1] as u32) << 8 | from[2] as u32; }
        window.pre_present_notify();
        if buffer.present().is_ok() { self.shown = Some(state); }
        #[cfg(feature = "sample")]
        if let Some(path) = std::env::var_os("HELIOPAUSE_PICTURE") { let _ = map.save_png(path); }
    }
    fn point(&mut self) {
        let Some((window, _)) = &self.window else { return };
        let s = window.inner_size().width as f32 / WIDTH;
        let (x, y) = (self.at.x as f32 / s, self.at.y as f32 / s);
        self.hand.over = self.spots.iter().find(|p| p.holds(x, y)).map(|p| p.action);
        window.set_cursor(if self.hand.over.is_some() { CursorIcon::Pointer } else { CursorIcon::Default });
    }
    fn prove(&mut self) {
        let Some(trial) = self.trial.as_mut().filter(|_| self.shown.is_some()) else { return };
        let (root, offline) = (self.engine.root(), self.engine.offline());
        if !trial.proved {
            if !trial.shown || trial.offline != offline { starter::shown(root, offline); (trial.shown, trial.offline) = (true, offline); }
            if platform::beside("fault").is_some_and(|f| f.trim() == "hang") { std::thread::sleep(Duration::from_secs(3600)); }
            if trial.beat.is_none_or(|b| b.elapsed() > Duration::from_secs(3)) { starter::beat(root); trial.beat = Some(Instant::now()); }
            trial.proved = self.engine.heard() && starter::proved(root);
            if trial.proved && platform::beside("fault").is_some_and(|f| f.trim() == "late") { std::process::abort(); }
        }
        let whole = trial.proved && self.engine.whole();
        if !whole && (trial.eased || !offline) { trial.calm = None; return; }
        if trial.calm.get_or_insert_with(Instant::now).elapsed() < CALM || !starter::calm(root, !whole) { return; }
        if whole { self.trial = None; } else { trial.eased = true; }
    }
    fn act(&mut self, action: Action, looped: &ActiveEventLoop) { if action == Action::Close { looped.exit(); } else { self.engine.act(action); } }
}

impl ApplicationHandler<()> for App {
    fn resumed(&mut self, looped: &ActiveEventLoop) {
        if self.window.is_some() { return; }
        // On a small screen the window shrinks with it instead of hanging over the edge.
        let room = looped.primary_monitor().or_else(|| looped.available_monitors().next()).map(|m| m.size().to_logical::<f64>(m.scale_factor()));
        let fit = room.map_or(1.0, |r| (r.width * 0.94 / WIDTH as f64).min(r.height * 0.86 / HEIGHT as f64)).clamp(0.5, 1.0);
        let attributes = Window::default_attributes().with_title(TITLE).with_resizable(false).with_theme(Some(Theme::Dark))
            .with_inner_size(LogicalSize::new(WIDTH as f64 * fit, HEIGHT as f64 * fit)).with_window_icon(icon());
        let window = Rc::new(looped.create_window(attributes).expect("no window"));
        if let Some(monitor) = window.current_monitor() {
            let (all, own, at) = (monitor.size(), window.outer_size(), monitor.position());
            window.set_outer_position(PhysicalPosition::new(at.x + (all.width as i32 - own.width as i32) / 2, at.y + (all.height as i32 - own.height as i32) * 2 / 5));
        }
        let context = softbuffer::Context::new(window.clone()).expect("no surface");
        let surface = softbuffer::Surface::new(&context, window.clone()).expect("no surface");
        self.window = Some((window, surface));
        self.draw();
    }
    fn user_event(&mut self, looped: &ActiveEventLoop, _: ()) {
        if self.engine.wants_restart() { looped.exit(); return; }
        self.draw();
    }
    fn about_to_wait(&mut self, looped: &ActiveEventLoop) {
        // Tests on a Mac nobody sits at: wait for Install or press a button by index.
        #[cfg(feature = "sample")]
        if let Some(file) = platform::sandbox().map(|h| h.join("press")) {
            let spot = std::fs::read_to_string(&file).ok().and_then(|t| match t.trim() {
                "Install" => self.spots.iter().find(|spot| spot.action == Action::Install),
                index => self.spots.get(index.parse::<usize>().ok()?),
            }).copied();
            if let Some(spot) = spot { let _ = std::fs::remove_file(file); self.act(spot.action, looped); }
        }
        self.draw();
        self.prove();
        looped.set_control_flow(ControlFlow::WaitUntil(Instant::now() + Duration::from_millis(250)));
    }
    fn window_event(&mut self, looped: &ActiveEventLoop, _: WindowId, event: WindowEvent) {
        match event {
            WindowEvent::Focused(true) => self.engine.focused(),
            WindowEvent::CloseRequested => looped.exit(),
            WindowEvent::RedrawRequested => { self.shown = None; self.draw(); }
            WindowEvent::CursorMoved { position, .. } => { self.at = position; self.point(); }
            WindowEvent::CursorLeft { .. } => self.hand.over = None,
            WindowEvent::MouseInput { state, button: MouseButton::Left, .. } => {
                self.hand.keyed = None;
                self.point();
                // A press counts where it is let go, and only if it began on the same button.
                match state {
                    ElementState::Pressed => self.hand.down = self.hand.over.is_some(),
                    ElementState::Released => { let hit = self.hand.over.filter(|_| self.hand.down); self.hand.down = false; if let Some(action) = hit { self.act(action, looped); } }
                }
            }
            WindowEvent::KeyboardInput { event, .. } if event.state == ElementState::Pressed && !event.repeat => match event.logical_key {
                Key::Named(NamedKey::Tab) => {
                    let next = self.hand.keyed.and_then(|k| self.spots.iter().position(|p| p.action == k)).map_or(0, |i| i + 1);
                    self.hand.keyed = self.spots.get(next % self.spots.len().max(1)).map(|p| p.action);
                }
                Key::Named(NamedKey::Enter | NamedKey::Space) => {
                    if let Some(action) = self.hand.keyed.filter(|k| self.spots.iter().any(|p| p.action == *k)).or(self.spots.first().map(|p| p.action)) { self.act(action, looped); }
                }
                Key::Named(NamedKey::Escape) => self.hand.keyed = None,
                _ => {}
            },
            _ => {}
        }
    }
}

fn icon() -> Option<winit::window::Icon> {
    let map = tiny_skia::Pixmap::decode_png(include_bytes!("../assets/Icon64.png")).ok()?;
    winit::window::Icon::from_rgba(map.pixels().iter().flat_map(|p| { let c = p.demultiply(); [c.red(), c.green(), c.blue(), c.alpha()] }).collect(), map.width(), map.height()).ok()
}

fn main() {
    let words: Vec<String> = std::env::args().skip(1).collect();
    let has = |word: &str| words.iter().any(|w| w == word);
    // A launcher asks a newer one for its number before it makes room for it.
    if has("--number") { println!("{}", launcher::number()); return; }
    if has("--mark") { println!("{}", launcher::MARK); return; }
    if platform::beside("fault").is_some_and(|f| f.trim() == "crash") { std::process::abort(); }
    if let Err(trouble) = run(has("--remove"), has("--after"), has("--opened")) { complain(&trouble); }
}

/// `after`: the launcher before this one is about to end. `opened`: the starter chose this one.
fn run(leaving: bool, after: bool, opened: bool) -> Result<(), Trouble> {
    let (address, key) = platform::origin();
    let store = Store::new(platform::root(), feed::open_keys(&key)?, feed::SYSTEM)?;
    let root = store.root.clone();
    let mut lock = platform::lock(&root).unwrap_or(None);
    for _ in 0..if after || opened { 100 } else { 0 } { if lock.is_some() { break; } std::thread::sleep(Duration::from_millis(100)); lock = platform::lock(&root).unwrap_or(None); }
    if !opened && !leaving {
        // Try a trial and its predecessor at most once each, even when a full disk
        // prevents the failed start from being recorded.
        let mut tried = Vec::new();
        lock = loop {
            match starter::choose(&root, launcher::number(), lock.take()) {
                Choice::Stay(own) => break Some(own),
                Choice::Front => break None,
                // The lock is given back only when the other one is on its way. Nobody can come between.
                Choice::Open(program, own) if tried.contains(&program) => break Some(own),
                Choice::Open(program, own) => match platform::launch(&program, "--opened") {
                    Ok(()) => return Ok(()),
                    Err(trouble) => {
                        launcher::report::note(&root, &format!("{}: {}", program.display(), trouble.detail));
                        let held = trouble.kind == Kind::Held;
                        starter::failed(&root, held);
                        if held { break Some(own); }
                        tried.push(program);
                        lock = Some(own);
                    }
                },
            }
        };
    }
    // Another one holds it and comes to the front. Or nobody can have it, and that has to be said.
    if lock.is_none() { platform::lock(&root)?; platform::front(&root); return Ok(()); }
    let looped = EventLoop::new().map_err(|e| Trouble::new(Kind::Other, e))?;
    let proxy = looped.create_proxy();
    let engine = Engine::start(store, Net::new(&address)?, leaving, move || { let _ = proxy.send_event(()); });
    let mut app = App { engine: engine.clone(), painter: Painter::new(), window: None, spots: vec![], hand: Hand::default(), at: Default::default(), shown: None, was_running: false, trial: opened.then(Trial::default) };
    let _ = looped.run_app(&mut app);
    drop(app);
    // Pieces already on the disk stay. The next start goes on from there.
    engine.close();
    let gone = engine.deck.lock().unwrap().gone;
    drop(lock);
    if engine.wants_restart() { if let Ok(own) = std::env::current_exe() { platform::launch(&own, "--after")?; } }
    if gone { platform::remove_rest(&root); }
    Ok(())
}

fn complain(trouble: &Trouble) {
    eprintln!("{:?}: {}", trouble.kind, trouble.detail);
    launcher::report::note(&platform::root(), &format!("{:?}: {}", trouble.kind, trouble.detail));
    platform::say(&trouble.sentence(false));
}
