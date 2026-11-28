//! Milestone 7: DXO's on-screen keyboard, driven by the controller and typing
//! into whatever app is in front. Milestone 11 gave it the layout and habits
//! of Windows 11's gamepad keyboard: four rows, a number hint on each top-row
//! letter, Ctrl / Win / Alt, symbol pages and a docked or floating panel.
//!
//! This file is the keyboard itself: the layout, where the highlight is, and
//! what each pad button does. It never touches Windows. The worker that owns
//! the keyboard feeds it the RAW pad state and sends whatever it returns as
//! real keystrokes; the UI only draws what `view()` and `layout_json()` say.
//! Running here (not in the UI) means presses are read at the pad's full
//! report rate and nothing is missed while the window is still appearing.
//!
//! Pad shortcuts (the Xbox / Windows gamepad-keyboard habits):
//!   D-pad / left stick  move the highlight      Cross / A      press the key
//!   Square / X          Backspace               Triangle / Y   Space
//!   Options / Menu      Enter                   Circle / B     close
//!   L1 / R1             move the text cursor    L3             Shift (twice = Caps)
//!   L2                  symbols                 Create / View  dock / undock
//!   R2 held + Cross     the number on a top-row letter (q = 1 ... p = 0)
//!   R2 held + Cross on Ctrl / Win / Alt   tap that key on its own (Win = Start)
//!   Right stick         move the panel while it is undocked
//! Ctrl, Win and Alt: one press = the next key only, a second press holds the
//! key down (locked) until a third press lets it go.
//! Everything wraps round the edges, and the column is remembered when moving
//! down onto the space bar and back up.
//! PS is the chord modifier: while it is held the keyboard ignores the pad.

use crate::state::{Buttons, PadState};
use std::time::{Duration, Instant};

pub const VK_BACK: u16 = 0x08;
pub const VK_TAB: u16 = 0x09;
pub const VK_RETURN: u16 = 0x0D;
pub const VK_ESCAPE: u16 = 0x1B;
pub const VK_SPACE: u16 = 0x20;
pub const VK_LEFT: u16 = 0x25;
pub const VK_RIGHT: u16 = 0x27;
pub const VK_LSHIFT: u16 = 0xA0;
pub const VK_LCONTROL: u16 = 0xA2;
pub const VK_LMENU: u16 = 0xA4;
pub const VK_LWIN: u16 = 0x5B;

/// Grid width in tenths of a letter key: a letter is 10 wide, the side keys 14.
pub const COLS: u8 = 128;
pub const ROWS: u8 = 4;

/// L2 and R2 are analogue: "pressed" past ON and "released" below OFF.
const TRIG_ON: f32 = 0.6;
const TRIG_OFF: f32 = 0.3;
/// L2 / R2 as bits beside the real buttons.
const L2_BIT: u32 = 1 << 31;
const R2_BIT: u32 = 1 << 30;
/// Stick gate for moving the highlight (with hysteresis).
const STICK_ON: f32 = 0.6;
const STICK_OFF: f32 = 0.4;
const MOVE_FIRST: Duration = Duration::from_millis(350);
const MOVE_REPEAT: Duration = Duration::from_millis(110);
const KEY_FIRST: Duration = Duration::from_millis(420);
const KEY_REPEAT: Duration = Duration::from_millis(70);
/// Right stick moving the floating panel: dead zone, and the share of the
/// free screen space crossed per second at full tilt.
const DRAG_DEAD: f32 = 0.2;
const DRAG_SPEED: f32 = 0.8;

/// What the worker sends to Windows.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum OskOut {
    /// A character, typed as text (independent of the PC's keyboard layout).
    Char(char),
    /// A key by virtual-key code (Enter, Backspace, arrows...), pressed and released.
    Key(u16),
    /// A key pressed and held (a modifier for a shortcut, or a locked one).
    Down(u16),
    /// A held key let go.
    Up(u16),
}

/// Ctrl, Win and Alt, in the order of `Osk::mods`.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Modifier {
    Ctrl = 0,
    Win = 1,
    Alt = 2,
}

impl Modifier {
    const ALL: [Modifier; 3] = [Modifier::Ctrl, Modifier::Win, Modifier::Alt];
    fn vk(self) -> u16 {
        match self {
            Modifier::Ctrl => VK_LCONTROL,
            Modifier::Win => VK_LWIN,
            Modifier::Alt => VK_LMENU,
        }
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum KeyKind {
    Char(char),
    Vk(u16),
    Shift,
    Symbols,
    Mod(Modifier),
    /// Dock to the bottom edge / float the panel.
    Dock,
    /// Next input language (Win + Space), as Windows' language key does.
    Lang,
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Key {
    pub label: String,
    pub kind: KeyKind,
    /// First column and width, in tenths of a letter key.
    pub col: u8,
    pub span: u8,
    /// R2 + Cross types this instead (the small number on top-row letters).
    pub alt: Option<char>,
    /// The shifted character, drawn small above the label (' under ").
    pub top: Option<char>,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum Shift {
    #[default]
    Off,
    /// The next letter only.
    Once,
    /// Caps lock.
    Lock,
}

/// What the UI needs to draw the keyboard.
#[derive(Debug, Clone, Copy, PartialEq, Default)]
pub struct OskView {
    pub open: bool,
    /// 0 lower case, 1 upper case, 2 symbols page 1, 3 symbols page 2.
    /// The key labels change with it.
    pub layer: u8,
    /// 0 off, 1 next letter, 2 caps lock.
    pub shift: u8,
    pub row: u8,
    /// Index of the highlighted key within its row.
    pub key: u8,
    /// Ctrl, Win, Alt: two bits each (bit 2n = next key only, bit 2n+1 = locked).
    pub mods: u8,
    /// Docked to the bottom edge (else floating).
    pub docked: bool,
    /// R2 is held: the number hints are what Cross types now.
    pub numbers: bool,
    /// Counts every key typed, so the UI can flash the key that was pressed.
    pub presses: u32,
    /// Where the floating panel sits, as a share of the free space (0..1) on
    /// each axis: 0,0 = top left, 1,1 = bottom right.
    pub pos: (f32, f32),
}

const LETTERS: [&str; 3] = ["qwertyuiop", "asdfghjkl'", "zxcvbnm,.?"];
const UPPER: [&str; 3] = ["QWERTYUIOP", "ASDFGHJKL\"", "ZXCVBNM;:!"];
const NUMBERS: &str = "1234567890";
const SYMBOLS_1: [&str; 3] = ["1234567890", "@#$%&-+()/", "*\"':;!?=_~"];
const SYMBOLS_2: [&str; 3] = ["€£¥¢^°={}\\", "[]<>|`©®™§", "¿¡«»…•¶×÷±"];

/// The key grid for one layer (0 lower, 1 upper, 2 and 3 the symbol pages).
/// Every layer has the same shape, so the highlight stays where it is when
/// Shift or symbols change the labels.
pub fn layout(layer: u8) -> Vec<Vec<Key>> {
    let table = match layer {
        1 => &UPPER,
        2 => &SYMBOLS_1,
        3 => &SYMBOLS_2,
        _ => &LETTERS,
    };
    let letters = layer < 2;
    let key = |label: &str, kind: KeyKind, col: u8, span: u8| Key { label: label.into(), kind, col, span, alt: None, top: None };
    let left = [("Esc", KeyKind::Vk(VK_ESCAPE)), ("Tab", KeyKind::Vk(VK_TAB)), ("Shift", KeyKind::Shift)];
    let right = [("Backspace", KeyKind::Vk(VK_BACK)), ("Enter", KeyKind::Vk(VK_RETURN)), ("Shift", KeyKind::Shift)];
    let page = if layer == 3 { "2/2" } else { "1/2" };
    let mut rows: Vec<Vec<Key>> = Vec::with_capacity(ROWS as usize);
    for (r, chars) in table.iter().enumerate() {
        let (l, lk) = left[r];
        let mut row = vec![key(if lk == KeyKind::Shift && !letters { page } else { l }, lk, 0, 14)];
        for (i, c) in chars.chars().enumerate() {
            let mut k = key(&c.to_string(), KeyKind::Char(c), 14 + 10 * i as u8, 10);
            if letters && r == 0 {
                k.alt = NUMBERS.chars().nth(i);
            }
            if letters && !c.is_alphabetic() {
                // the punctuation keys show their shifted character on top
                k.top = UPPER[r].chars().nth(i).filter(|_| layer == 0);
            }
            row.push(k);
        }
        let (rl, rk) = right[r];
        row.push(key(if rk == KeyKind::Shift && !letters { page } else { rl }, rk, 114, 14));
        rows.push(row);
    }
    rows.push(vec![
        key(if letters { "&123" } else { "abc" }, KeyKind::Symbols, 0, 14),
        key("Ctrl", KeyKind::Mod(Modifier::Ctrl), 14, 10),
        key("Win", KeyKind::Mod(Modifier::Win), 24, 10),
        key("Alt", KeyKind::Mod(Modifier::Alt), 34, 10),
        key("Space", KeyKind::Vk(VK_SPACE), 44, 47),
        key("Dock", KeyKind::Dock, 91, 9),
        key("Left", KeyKind::Vk(VK_LEFT), 100, 9),
        key("Right", KeyKind::Vk(VK_RIGHT), 109, 9),
        key("ENG", KeyKind::Lang, 118, 10),
    ]);
    rows
}

/// Keys worth repeating while held.
fn repeats(vk: u16) -> bool {
    matches!(vk, VK_BACK | VK_LEFT | VK_RIGHT | VK_SPACE)
}

/// The virtual key for a character typed as part of a shortcut (Ctrl + C),
/// and whether it needs Shift. Letters, digits and space only: other
/// characters sit on different keys in every keyboard layout, so they are
/// still typed as text.
fn shortcut_vk(c: char) -> Option<(u16, bool)> {
    match c {
        'a'..='z' => Some((c.to_ascii_uppercase() as u16, false)),
        'A'..='Z' => Some((c as u16, true)),
        '0'..='9' => Some((c as u16, false)),
        ' ' => Some((VK_SPACE, false)),
        _ => None,
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
enum ModState {
    #[default]
    Off,
    Once,
    Lock,
}

/// What a held button repeats.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Repeat {
    Vk(u16),
}

#[derive(Debug)]
pub struct Osk {
    open: bool,
    symbols: bool,
    /// Symbol page: false = 1/2, true = 2/2.
    page2: bool,
    shift: Shift,
    mods: [ModState; 3],
    docked: bool,
    pos: (f32, f32),
    row: u8,
    key: u8,
    /// The column the player is "in" (centre of the key, in tenths): kept
    /// through vertical moves so going down onto Space and back up returns to
    /// the same letter.
    col: u8,
    presses: u32,
    /// Buttons last step (plus L2_BIT / R2_BIT), for edge detection.
    prev: u32,
    l2_down: bool,
    r2_down: bool,
    dir: u8,
    dir_next: Option<Instant>,
    /// A key repeating while its button is held: (what, the button, next time).
    held: Option<(Repeat, u32, Instant)>,
    /// Time of the last step, for moving the floating panel smoothly.
    last_step: Option<Instant>,
}

impl Default for Osk {
    fn default() -> Self {
        Osk {
            open: false,
            symbols: false,
            page2: false,
            shift: Shift::Off,
            mods: [ModState::Off; 3],
            docked: true,
            pos: (0.5, 1.0),
            row: 0,
            key: 1,
            col: 19,
            presses: 0,
            prev: u32::MAX,
            l2_down: false,
            r2_down: false,
            dir: 0,
            dir_next: None,
            held: None,
            last_step: None,
        }
    }
}

impl Osk {
    pub fn is_open(&self) -> bool {
        self.open
    }

    /// Show the keyboard. Buttons already held (the ones that opened it) do
    /// nothing until they are let go and pressed again.
    pub fn open(&mut self) {
        if self.open {
            return;
        }
        self.open = true;
        self.symbols = false;
        self.page2 = false;
        self.shift = Shift::Off;
        self.mods = [ModState::Off; 3];
        self.prev = u32::MAX;
        self.l2_down = true;
        self.r2_down = false;
        self.dir = 0;
        self.dir_next = None;
        self.held = None;
        self.last_step = None;
    }

    /// Hide the keyboard. Returns the key releases for any locked Ctrl / Win /
    /// Alt, which must be sent so no key is left held down.
    #[must_use]
    pub fn close(&mut self) -> Vec<OskOut> {
        let mut out = Vec::new();
        for m in Modifier::ALL {
            if self.mods[m as usize] == ModState::Lock {
                out.push(OskOut::Up(m.vk()));
            }
        }
        self.mods = [ModState::Off; 3];
        self.open = false;
        self.held = None;
        self.dir = 0;
        out
    }

    /// Docked or floating, and where the floating panel sits (both 0..1).
    /// The UI restores the last place with this when the app starts.
    pub fn set_dock(&mut self, docked: bool, pos: (f32, f32)) {
        self.docked = docked;
        self.pos = (pos.0.clamp(0.0, 1.0), pos.1.clamp(0.0, 1.0));
    }

    fn layer(&self) -> u8 {
        match (self.symbols, self.page2) {
            (true, false) => 2,
            (true, true) => 3,
            _ if self.shift != Shift::Off => 1,
            _ => 0,
        }
    }

    pub fn view(&self) -> OskView {
        let mut mods = 0u8;
        for m in Modifier::ALL {
            mods |= match self.mods[m as usize] {
                ModState::Off => 0,
                ModState::Once => 1,
                ModState::Lock => 2,
            } << (2 * m as u8);
        }
        OskView {
            open: self.open,
            layer: self.layer(),
            shift: match self.shift {
                Shift::Off => 0,
                Shift::Once => 1,
                Shift::Lock => 2,
            },
            row: self.row,
            key: self.key,
            mods,
            docked: self.docked,
            numbers: self.r2_down && self.open,
            presses: self.presses,
            pos: self.pos,
        }
    }

    fn rows(&self) -> Vec<Vec<Key>> {
        layout(self.layer())
    }

    /// The current layer as JSON for the UI:
    /// `{"cols":128,"rows":[[{"label":"q","col":14,"span":10,"kind":"char","id":"","alt":"1","top":""}, ...], ...]}`.
    /// kind: "char", "key", "shift", "symbols", "mod", "dock", "lang".
    /// id names the non-character keys so the UI can draw an icon:
    /// esc tab shift back enter symbols ctrl win alt space dock left right lang.
    pub fn layout_json(&self) -> String {
        let rows: Vec<Vec<serde_json::Value>> = self
            .rows()
            .iter()
            .map(|row| {
                row.iter()
                    .map(|k| {
                        let (kind, id) = match k.kind {
                            KeyKind::Char(_) => ("char", ""),
                            KeyKind::Vk(VK_ESCAPE) => ("key", "esc"),
                            KeyKind::Vk(VK_TAB) => ("key", "tab"),
                            KeyKind::Vk(VK_BACK) => ("key", "back"),
                            KeyKind::Vk(VK_RETURN) => ("key", "enter"),
                            KeyKind::Vk(VK_SPACE) => ("key", "space"),
                            KeyKind::Vk(VK_LEFT) => ("key", "left"),
                            KeyKind::Vk(VK_RIGHT) => ("key", "right"),
                            KeyKind::Vk(_) => ("key", ""),
                            KeyKind::Shift => ("shift", "shift"),
                            KeyKind::Symbols => ("symbols", "symbols"),
                            KeyKind::Mod(Modifier::Ctrl) => ("mod", "ctrl"),
                            KeyKind::Mod(Modifier::Win) => ("mod", "win"),
                            KeyKind::Mod(Modifier::Alt) => ("mod", "alt"),
                            KeyKind::Dock => ("dock", "dock"),
                            KeyKind::Lang => ("lang", "lang"),
                        };
                        let s = |c: Option<char>| c.map(String::from).unwrap_or_default();
                        serde_json::json!({
                            "label": k.label, "col": k.col, "span": k.span, "kind": kind, "id": id,
                            "alt": s(k.alt), "top": s(k.top),
                        })
                    })
                    .collect()
            })
            .collect();
        serde_json::json!({ "cols": COLS, "rows": rows }).to_string()
    }

    /// Feed one RAW pad report. Returns what to type, in order.
    pub fn step(&mut self, raw: &PadState, now: Instant) -> Vec<OskOut> {
        let mut out = Vec::new();
        if !self.open {
            return out;
        }
        let dt = self.last_step.map_or(0.0, |t| now.saturating_duration_since(t).as_secs_f32().min(0.1));
        self.last_step = Some(now);
        // The triggers as buttons, with hysteresis so a half-held trigger doesn't chatter.
        self.l2_down = if self.l2_down { raw.l2 > TRIG_OFF } else { raw.l2 >= TRIG_ON };
        self.r2_down = if self.r2_down { raw.r2 > TRIG_OFF } else { raw.r2 >= TRIG_ON };
        let b = raw.buttons.0 & !(L2_BIT | R2_BIT)
            | if self.l2_down { L2_BIT } else { 0 }
            | if self.r2_down { R2_BIT } else { 0 };

        // PS held: the chord layer owns the pad (PS + D-pad is volume, not typing).
        if b & Buttons::HOME != 0 {
            self.prev = b;
            self.dir = 0;
            self.held = None;
            return out;
        }
        let prev = self.prev;
        let edge = |bit: u32| b & bit != 0 && prev & bit == 0;

        // ---- right stick: move the floating panel ----
        if !self.docked && prev != u32::MAX {
            let push = |v: f32| if v.abs() < DRAG_DEAD { 0.0 } else { (v - DRAG_DEAD * v.signum()) / (1.0 - DRAG_DEAD) };
            let (dx, dy) = (push(raw.rx), push(raw.ry));
            if dx != 0.0 || dy != 0.0 {
                // +Y on the stick is up; the position's y grows downwards.
                self.pos.0 = (self.pos.0 + dx * DRAG_SPEED * dt).clamp(0.0, 1.0);
                self.pos.1 = (self.pos.1 - dy * DRAG_SPEED * dt).clamp(0.0, 1.0);
            }
        }

        // ---- move the highlight: D-pad first, then the left stick ----
        let mut dir = 0u8;
        if b & Buttons::DPAD_UP != 0 {
            dir = 1;
        } else if b & Buttons::DPAD_DOWN != 0 {
            dir = 2;
        } else if b & Buttons::DPAD_LEFT != 0 {
            dir = 3;
        } else if b & Buttons::DPAD_RIGHT != 0 {
            dir = 4;
        } else if prev != u32::MAX {
            let gate = if self.dir == 0 { STICK_ON } else { STICK_OFF };
            if raw.lx.abs().max(raw.ly.abs()) >= gate {
                dir = if raw.lx.abs() > raw.ly.abs() {
                    if raw.lx > 0.0 { 4 } else { 3 }
                } else if raw.ly > 0.0 {
                    1 // +Y = up
                } else {
                    2
                };
            }
        }
        // A direction held from before the keyboard opened waits for a release.
        let dpad = Buttons::DPAD_UP | Buttons::DPAD_DOWN | Buttons::DPAD_LEFT | Buttons::DPAD_RIGHT;
        if prev == u32::MAX && b & dpad != 0 {
            dir = 0;
        }
        if dir == 0 {
            self.dir = 0;
            self.dir_next = None;
        } else if dir != self.dir {
            self.dir = dir;
            self.dir_next = Some(now + MOVE_FIRST);
            self.move_highlight(dir);
        } else if self.dir_next.is_some_and(|t| now >= t) {
            self.dir_next = Some(now + MOVE_REPEAT);
            self.move_highlight(dir);
        }

        // ---- buttons ----
        if prev != u32::MAX || b == 0 {
            if edge(Buttons::EAST) {
                out.extend(self.close());
                self.prev = b;
                return out;
            }
            if edge(L2_BIT) {
                self.toggle_symbols();
            }
            if edge(Buttons::L3) {
                self.press_shift();
            }
            if edge(Buttons::SELECT) {
                self.docked = !self.docked;
            }
            if edge(Buttons::SOUTH) {
                self.press_highlighted(&mut out, now, true);
                if !self.open {
                    self.prev = b;
                    return out;
                }
            }
            for (bit, vk) in [
                (Buttons::WEST, VK_BACK),
                (Buttons::NORTH, VK_SPACE),
                (Buttons::START, VK_RETURN),
                (Buttons::L1, VK_LEFT),
                (Buttons::R1, VK_RIGHT),
            ] {
                if edge(bit) {
                    self.type_vk(vk, &mut out);
                    // Enter never repeats: a held Options must not send a form twice.
                    self.held = repeats(vk).then_some((Repeat::Vk(vk), bit, now + KEY_FIRST));
                }
            }
        }

        // ---- repeat while the button stays down ----
        if let Some((what, bit, next)) = self.held {
            if b & bit == 0 {
                self.held = None;
            } else if now >= next {
                let Repeat::Vk(vk) = what;
                self.type_vk(vk, &mut out);
                self.held = Some((what, bit, now + KEY_REPEAT));
            }
        }

        self.prev = b;
        out
    }

    /// A key clicked with the mouse or tapped on a touch screen: move the
    /// highlight there and press it once.
    pub fn press_at(&mut self, row: u8, key: u8, now: Instant) -> Vec<OskOut> {
        let mut out = Vec::new();
        if !self.open {
            return out;
        }
        let rows = self.rows();
        let Some(k) = rows.get(row as usize).and_then(|r| r.get(key as usize)) else { return out };
        self.row = row;
        self.key = key;
        self.col = k.col + k.span / 2;
        self.press_highlighted(&mut out, now, false);
        self.held = None; // a click is one press; only a held pad button repeats
        out
    }

    /// Dock or float from the UI (the button in the panel's top bar).
    pub fn toggle_dock(&mut self) {
        self.docked = !self.docked;
    }

    fn toggle_symbols(&mut self) {
        self.symbols = !self.symbols;
        self.page2 = false;
    }

    /// Shift on the letters; on the symbols it turns the page.
    fn press_shift(&mut self) {
        if self.symbols {
            self.page2 = !self.page2;
            return;
        }
        self.shift = match self.shift {
            Shift::Off => Shift::Once,
            Shift::Once => Shift::Lock,
            Shift::Lock => Shift::Off,
        };
    }

    fn count(&mut self) {
        self.presses = self.presses.wrapping_add(1);
    }

    /// Ctrl / Win / Alt pressed: off -> next key only -> held down -> off.
    fn press_mod(&mut self, m: Modifier, out: &mut Vec<OskOut>) {
        let i = m as usize;
        self.mods[i] = match self.mods[i] {
            ModState::Off => ModState::Once,
            ModState::Once => {
                out.push(OskOut::Down(m.vk()));
                ModState::Lock
            }
            ModState::Lock => {
                out.push(OskOut::Up(m.vk()));
                ModState::Off
            }
        };
    }

    /// R2 + Cross on Ctrl / Win / Alt: tap the key on its own (Win opens Start).
    fn tap_mod(&mut self, m: Modifier, out: &mut Vec<OskOut>) {
        let i = m as usize;
        match self.mods[i] {
            ModState::Lock => out.push(OskOut::Up(m.vk())),
            _ => out.push(OskOut::Key(m.vk())),
        }
        self.mods[i] = ModState::Off;
        self.count();
    }

    /// The modifiers set for the next key only: pressed before it, released after.
    fn once_mods(&self) -> Vec<u16> {
        Modifier::ALL.iter().filter(|m| self.mods[**m as usize] == ModState::Once).map(|m| m.vk()).collect()
    }

    fn any_mod(&self) -> bool {
        self.mods.iter().any(|m| *m != ModState::Off)
    }

    fn clear_once_mods(&mut self) {
        for m in self.mods.iter_mut() {
            if *m == ModState::Once {
                *m = ModState::Off;
            }
        }
    }

    /// A key by code, with any one-shot modifiers wrapped round it.
    fn type_vk(&mut self, vk: u16, out: &mut Vec<OskOut>) {
        let once = self.once_mods();
        out.extend(once.iter().map(|m| OskOut::Down(*m)));
        out.push(OskOut::Key(vk));
        out.extend(once.iter().rev().map(|m| OskOut::Up(*m)));
        self.clear_once_mods();
        self.count();
    }

    /// A character: as text, or as a shortcut key when Ctrl / Win / Alt is on.
    fn type_char(&mut self, c: char, out: &mut Vec<OskOut>) {
        match shortcut_vk(c).filter(|_| self.any_mod()) {
            Some((vk, shifted)) => {
                let once = self.once_mods();
                out.extend(once.iter().map(|m| OskOut::Down(*m)));
                if shifted {
                    out.push(OskOut::Down(VK_LSHIFT));
                }
                out.push(OskOut::Key(vk));
                if shifted {
                    out.push(OskOut::Up(VK_LSHIFT));
                }
                out.extend(once.iter().rev().map(|m| OskOut::Up(*m)));
            }
            None => out.push(OskOut::Char(c)),
        }
        self.clear_once_mods();
        self.count();
    }

    /// Cross (or a click) on the highlighted key. `pad`: pressed with the
    /// controller, so R2 can pick the number and a held Cross can repeat.
    fn press_highlighted(&mut self, out: &mut Vec<OskOut>, now: Instant, pad: bool) {
        let rows = self.rows();
        let Some(k) = rows.get(self.row as usize).and_then(|r| r.get(self.key as usize)) else { return };
        let r2 = pad && self.r2_down;
        match k.kind {
            KeyKind::Char(c) => {
                let c = if r2 { k.alt.unwrap_or(c) } else { c };
                self.type_char(c, out);
                if self.shift == Shift::Once && !self.symbols && !r2 {
                    self.shift = Shift::Off;
                }
            }
            KeyKind::Vk(vk) => {
                self.type_vk(vk, out);
                if pad {
                    self.held = repeats(vk).then_some((Repeat::Vk(vk), Buttons::SOUTH, now + KEY_FIRST));
                }
            }
            KeyKind::Shift => self.press_shift(),
            KeyKind::Symbols => self.toggle_symbols(),
            KeyKind::Mod(m) if r2 => self.tap_mod(m, out),
            KeyKind::Mod(m) => self.press_mod(m, out),
            KeyKind::Dock => self.docked = !self.docked,
            KeyKind::Lang => {
                out.extend([OskOut::Down(VK_LWIN), OskOut::Key(VK_SPACE), OskOut::Up(VK_LWIN)]);
                self.count();
            }
        }
    }

    /// 1 up, 2 down, 3 left, 4 right. Every edge wraps round.
    fn move_highlight(&mut self, dir: u8) {
        let rows = layout(0); // the shape is the same on every layer
        match dir {
            1 | 2 => {
                self.row = if dir == 1 { (self.row + ROWS - 1) % ROWS } else { (self.row + 1) % ROWS };
                let row = &rows[self.row as usize];
                self.key = row.iter().position(|k| self.col >= k.col && self.col < k.col + k.span).unwrap_or(0) as u8;
            }
            _ => {
                let n = rows[self.row as usize].len() as u8;
                self.key = if dir == 3 { (self.key + n - 1) % n } else { (self.key + 1) % n };
                let k = &rows[self.row as usize][self.key as usize];
                self.col = k.col + k.span / 2;
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn pad(bits: &[u32]) -> PadState {
        let mut s = PadState::default();
        for b in bits {
            s.buttons.set(*b, true);
        }
        s
    }

    /// An open keyboard that has already seen the pad at rest.
    fn open() -> (Osk, Instant) {
        let mut k = Osk::default();
        let t = Instant::now();
        k.open();
        assert!(k.step(&PadState::default(), t).is_empty());
        (k, t)
    }

    /// Press and release one button; returns what was typed.
    fn tap(k: &mut Osk, bit: u32, t: Instant) -> Vec<OskOut> {
        let out = k.step(&pad(&[bit]), t);
        k.step(&PadState::default(), t + Duration::from_millis(30));
        out
    }

    /// Move the highlight to (row, key) the way a player would.
    fn go(k: &mut Osk, row: u8, key: u8, t: Instant) {
        while k.view().row != row {
            tap(k, Buttons::DPAD_DOWN, t);
        }
        while k.view().key != key {
            tap(k, Buttons::DPAD_RIGHT, t);
        }
    }

    #[test]
    fn every_row_fills_the_grid_exactly() {
        for layer in 0..4 {
            let rows = layout(layer);
            assert_eq!(rows.len(), ROWS as usize);
            for row in rows {
                let mut next = 0;
                for k in &row {
                    assert_eq!(k.col, next, "keys sit edge to edge");
                    next += k.span;
                }
                assert_eq!(next, COLS);
            }
            // the same shape on every layer
            let shape: Vec<usize> = layout(layer).iter().map(|r| r.len()).collect();
            assert_eq!(shape, vec![12, 12, 12, 9]);
        }
    }

    #[test]
    fn cross_types_the_highlighted_key() {
        let (mut k, t) = open();
        // starts on "q"
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('q')]);
        tap(&mut k, Buttons::DPAD_RIGHT, t);
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('w')]);
        tap(&mut k, Buttons::DPAD_DOWN, t);
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('s')]);
        assert_eq!(k.view().presses, 3);
    }

    #[test]
    fn r2_types_the_number_hint() {
        let (mut k, t) = open();
        let mut s = pad(&[Buttons::SOUTH]);
        s.r2 = 1.0;
        let mut r2 = PadState::default();
        r2.r2 = 1.0;
        k.step(&r2, t);
        assert!(k.view().numbers);
        assert_eq!(k.step(&s, t), vec![OskOut::Char('1')], "R2 + q = 1");
        k.step(&r2, t);
        tap(&mut k, Buttons::DPAD_LEFT, t); // q -> Esc
        tap(&mut k, Buttons::DPAD_LEFT, t); // Esc -> Backspace (wraps)
        tap(&mut k, Buttons::DPAD_LEFT, t); // p
        k.step(&r2, t);
        assert_eq!(k.step(&s, t), vec![OskOut::Char('0')], "R2 + p = 0");
        k.step(&PadState::default(), t);
        assert!(!k.view().numbers);
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('p')]);
    }

    #[test]
    fn shortcut_buttons() {
        let (mut k, t) = open();
        assert_eq!(tap(&mut k, Buttons::WEST, t), vec![OskOut::Key(VK_BACK)]);
        assert_eq!(tap(&mut k, Buttons::NORTH, t), vec![OskOut::Key(VK_SPACE)]);
        assert_eq!(tap(&mut k, Buttons::START, t), vec![OskOut::Key(VK_RETURN)]);
        assert_eq!(tap(&mut k, Buttons::L1, t), vec![OskOut::Key(VK_LEFT)]);
        assert_eq!(tap(&mut k, Buttons::R1, t), vec![OskOut::Key(VK_RIGHT)]);
        assert!(k.view().docked);
        tap(&mut k, Buttons::SELECT, t);
        assert!(!k.view().docked, "View / Create undocks");
        tap(&mut k, Buttons::SELECT, t);
        assert!(k.view().docked);
        assert!(k.is_open());
        assert!(tap(&mut k, Buttons::EAST, t).is_empty());
        assert!(!k.is_open(), "Circle closes the keyboard");
    }

    #[test]
    fn shift_is_one_letter_then_caps_then_off() {
        let (mut k, t) = open();
        tap(&mut k, Buttons::L3, t);
        assert_eq!(k.view().layer, 1);
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('Q')]);
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('q')], "one letter only");
        tap(&mut k, Buttons::L3, t);
        tap(&mut k, Buttons::L3, t);
        assert_eq!(k.view().shift, 2, "twice = caps lock");
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('Q')]);
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('Q')]);
        tap(&mut k, Buttons::L3, t);
        assert_eq!(k.view().shift, 0);
    }

    #[test]
    fn shifted_punctuation_matches_the_small_label() {
        let (mut k, t) = open();
        go(&mut k, 1, 10, t); // the ' key
        let json: serde_json::Value = serde_json::from_str(&k.layout_json()).unwrap();
        assert_eq!(json["rows"][1][10]["top"], "\"");
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('\'')]);
        tap(&mut k, Buttons::L3, t);
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('"')]);
    }

    #[test]
    fn l2_switches_to_symbols_and_shift_turns_the_page() {
        let (mut k, t) = open();
        let mut pulled = PadState::default();
        pulled.l2 = 1.0;
        k.step(&pulled, t);
        k.step(&PadState::default(), t);
        assert_eq!(k.view().layer, 2);
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('1')]);
        tap(&mut k, Buttons::L3, t);
        assert_eq!(k.view().layer, 3, "Shift = page 2");
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('€')]);
        tap(&mut k, Buttons::L3, t);
        assert_eq!(k.view().layer, 2);
        // a trigger resting half-way does not flip it back and forth
        pulled.l2 = 0.45;
        k.step(&pulled, t);
        assert_eq!(k.view().layer, 2);
        pulled.l2 = 1.0;
        k.step(&pulled, t);
        assert_eq!(k.view().layer, 0);
    }

    #[test]
    fn backspace_and_space_repeat_while_held_but_enter_does_not() {
        let (mut k, t) = open();
        for bit in [Buttons::WEST, Buttons::NORTH] {
            let held = pad(&[bit]);
            assert_eq!(k.step(&held, t).len(), 1);
            assert!(k.step(&held, t + Duration::from_millis(200)).is_empty(), "not yet");
            assert_eq!(k.step(&held, t + Duration::from_millis(430)).len(), 1);
            assert_eq!(k.step(&held, t + Duration::from_millis(505)).len(), 1);
            assert!(k.step(&PadState::default(), t + Duration::from_millis(520)).is_empty());
            assert!(k.step(&PadState::default(), t + Duration::from_millis(900)).is_empty(), "stops on release");
        }
        let options = pad(&[Buttons::START]);
        assert_eq!(k.step(&options, t + Duration::from_secs(2)).len(), 1);
        assert!(k.step(&options, t + Duration::from_secs(4)).is_empty());
    }

    #[test]
    fn ctrl_once_wraps_the_next_key_only() {
        let (mut k, t) = open();
        go(&mut k, 3, 1, t); // Ctrl
        assert!(tap(&mut k, Buttons::SOUTH, t).is_empty());
        assert_eq!(k.view().mods, 0b01);
        go(&mut k, 2, 3, t); // c (down wraps from row 3 to 0, then on to 2)
        assert_eq!(
            tap(&mut k, Buttons::SOUTH, t),
            vec![OskOut::Down(VK_LCONTROL), OskOut::Key('C' as u16), OskOut::Up(VK_LCONTROL)]
        );
        assert_eq!(k.view().mods, 0);
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('c')], "next key only");
        // a shortcut on a pad button too: Ctrl + Backspace
        go(&mut k, 3, 1, t);
        tap(&mut k, Buttons::SOUTH, t);
        assert_eq!(
            tap(&mut k, Buttons::WEST, t),
            vec![OskOut::Down(VK_LCONTROL), OskOut::Key(VK_BACK), OskOut::Up(VK_LCONTROL)]
        );
    }

    #[test]
    fn alt_locked_holds_the_key_for_alt_tab_and_close_lets_go() {
        let (mut k, t) = open();
        go(&mut k, 3, 3, t); // Alt
        assert!(tap(&mut k, Buttons::SOUTH, t).is_empty());
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Down(VK_LMENU)], "twice = held");
        assert_eq!(k.view().mods, 0b10_00_00);
        go(&mut k, 1, 0, t); // Tab
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Key(VK_TAB)]);
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Key(VK_TAB)], "still held");
        assert_eq!(tap(&mut k, Buttons::EAST, t), vec![OskOut::Up(VK_LMENU)], "closing lets go");
        assert!(!k.is_open());
        k.open();
        assert_eq!(k.view().mods, 0);
    }

    #[test]
    fn win_locked_then_pressed_again_lets_go_and_r2_taps_it_alone() {
        let (mut k, t) = open();
        go(&mut k, 3, 2, t); // Win
        tap(&mut k, Buttons::SOUTH, t);
        tap(&mut k, Buttons::SOUTH, t);
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Up(VK_LWIN)]);
        assert_eq!(k.view().mods, 0);
        let mut r2 = PadState::default();
        r2.r2 = 1.0;
        k.step(&r2, t);
        let mut s = pad(&[Buttons::SOUTH]);
        s.r2 = 1.0;
        assert_eq!(k.step(&s, t), vec![OskOut::Key(VK_LWIN)], "R2 + Win = Start");
        assert_eq!(k.view().mods, 0);
    }

    #[test]
    fn close_from_outside_releases_locked_keys() {
        let (mut k, t) = open();
        go(&mut k, 3, 1, t);
        tap(&mut k, Buttons::SOUTH, t);
        tap(&mut k, Buttons::SOUTH, t);
        assert_eq!(k.close(), vec![OskOut::Up(VK_LCONTROL)]);
        assert!(k.close().is_empty());
    }

    #[test]
    fn language_key_sends_win_space() {
        let (mut k, t) = open();
        go(&mut k, 3, 8, t);
        assert_eq!(
            tap(&mut k, Buttons::SOUTH, t),
            vec![OskOut::Down(VK_LWIN), OskOut::Key(VK_SPACE), OskOut::Up(VK_LWIN)]
        );
    }

    #[test]
    fn right_stick_moves_the_floating_panel_only() {
        let (mut k, t) = open();
        let mut s = PadState::default();
        s.rx = 1.0;
        k.step(&s, t + Duration::from_millis(50));
        assert_eq!(k.view().pos, (0.5, 1.0), "docked: the stick does nothing");
        k.toggle_dock();
        k.step(&s, t + Duration::from_millis(100));
        assert!((k.view().pos.0 - 0.54).abs() < 0.001, "{:?}", k.view().pos);
        s.rx = 0.0;
        s.ry = 1.0; // up
        k.step(&s, t + Duration::from_millis(150));
        assert!(k.view().pos.1 < 1.0);
        s.ry = 0.1; // inside the dead zone
        let before = k.view().pos;
        k.step(&s, t + Duration::from_millis(200));
        assert_eq!(k.view().pos, before);
        k.set_dock(true, (3.0, -1.0));
        assert_eq!(k.view().pos, (1.0, 0.0), "clamped");
    }

    #[test]
    fn buttons_held_when_it_opens_do_nothing_until_released() {
        let mut k = Osk::default();
        let t = Instant::now();
        k.open();
        // Opened by Cross on a text box: Cross is still down.
        assert!(k.step(&pad(&[Buttons::SOUTH]), t).is_empty());
        assert!(k.step(&pad(&[Buttons::SOUTH]), t + Duration::from_millis(600)).is_empty());
        k.step(&PadState::default(), t + Duration::from_millis(700));
        assert_eq!(k.step(&pad(&[Buttons::SOUTH]), t + Duration::from_millis(800)), vec![OskOut::Char('q')]);
    }

    #[test]
    fn ps_held_hands_the_pad_to_the_chord_layer() {
        let (mut k, t) = open();
        let before = k.view();
        // PS + D-pad Up is volume: the highlight must not move, nothing is typed.
        assert!(k.step(&pad(&[Buttons::HOME, Buttons::DPAD_UP, Buttons::SOUTH]), t).is_empty());
        assert_eq!(k.view(), before);
        // PS let go first, Cross still down: still nothing.
        assert!(k.step(&pad(&[Buttons::SOUTH]), t + Duration::from_millis(20)).is_empty());
    }

    #[test]
    fn highlight_wraps_and_remembers_its_column_through_space() {
        let (mut k, t) = open();
        // q -> Esc -> left wraps to Backspace at the end of the row
        tap(&mut k, Buttons::DPAD_LEFT, t);
        tap(&mut k, Buttons::DPAD_LEFT, t);
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Key(VK_BACK)]);
        tap(&mut k, Buttons::DPAD_RIGHT, t); // Esc
        for _ in 0..7 {
            tap(&mut k, Buttons::DPAD_RIGHT, t); // u
        }
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('u')]);
        for _ in 0..3 {
            tap(&mut k, Buttons::DPAD_DOWN, t); // j, m, Space
        }
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Key(VK_SPACE)]);
        tap(&mut k, Buttons::DPAD_UP, t);
        assert_eq!(tap(&mut k, Buttons::SOUTH, t), vec![OskOut::Char('m')], "back up into the same column");
        // up from the top row wraps to the bottom row
        for _ in 0..3 {
            tap(&mut k, Buttons::DPAD_UP, t);
        }
        assert_eq!(k.view().row, 3);
    }

    #[test]
    fn stick_moves_once_then_repeats() {
        let (mut k, t) = open();
        let mut s = PadState::default();
        s.lx = 1.0;
        k.step(&s, t);
        assert_eq!(k.view().key, 2);
        k.step(&s, t + Duration::from_millis(100));
        assert_eq!(k.view().key, 2, "held: waits before repeating");
        k.step(&s, t + Duration::from_millis(360));
        assert_eq!(k.view().key, 3);
        k.step(&s, t + Duration::from_millis(480));
        assert_eq!(k.view().key, 4);
    }

    #[test]
    fn a_clicked_key_is_pressed_once_and_takes_the_highlight() {
        let (mut k, t) = open();
        assert_eq!(k.press_at(1, 4, t), vec![OskOut::Char('f')]);
        assert_eq!((k.view().row, k.view().key), (1, 4));
        assert_eq!(k.press_at(0, 11, t), vec![OskOut::Key(VK_BACK)]);
        assert!(k.step(&PadState::default(), t + Duration::from_secs(2)).is_empty(), "no repeat from a click");
        assert!(k.press_at(9, 9, t).is_empty(), "outside the grid");
        k.press_at(3, 5, t);
        assert!(!k.view().docked, "the dock key");
    }

    #[test]
    fn layout_json() {
        let (k, _) = open();
        let v: serde_json::Value = serde_json::from_str(&k.layout_json()).unwrap();
        assert_eq!(v["cols"], 128);
        assert_eq!(v["rows"][0][1]["label"], "q");
        assert_eq!(v["rows"][0][1]["alt"], "1");
        assert_eq!(v["rows"][0][11]["id"], "back");
        assert_eq!(v["rows"][3][4]["span"], 47);
        assert_eq!(v["rows"][3][2]["id"], "win");
        assert_eq!(v["rows"][3][5]["kind"], "dock");
    }

    #[test]
    fn closed_types_nothing() {
        let (mut k, t) = open();
        let _ = k.close();
        assert!(k.step(&pad(&[Buttons::SOUTH]), t).is_empty());
    }
}
