//! M3/M5: transforms between the physical state and what the virtual pad sees:
//! deadzones, response curves, button remaps.

use crate::profile::{Curve, Profile};
use crate::state::{Buttons, PadState};

/// Radial deadzone + outer clamp + response curve on one stick.
pub fn shape_stick(x: f32, y: f32, inner: f32, outer: f32, curve: Curve) -> (f32, f32) {
    let mag = (x * x + y * y).sqrt();
    if mag <= inner || mag == 0.0 {
        return (0.0, 0.0);
    }
    let outer = outer.max(inner + 0.01);
    let t = ((mag - inner) / (outer - inner)).clamp(0.0, 1.0);
    let scaled = curve.apply(t);
    (x / mag * scaled, y / mag * scaled)
}

/// Square (axial) deadzone: each axis gets its own inner/outer and curve.
pub fn shape_stick_square(x: f32, y: f32, inner: f32, outer: f32, curve: Curve) -> (f32, f32) {
    let outer = outer.max(inner + 0.01);
    let axis = |v: f32| -> f32 {
        let m = v.abs();
        if m <= inner {
            return 0.0;
        }
        v.signum() * curve.apply(((m - inner) / (outer - inner)).clamp(0.0, 1.0))
    };
    (axis(x), axis(y))
}

/// Anti-deadzone per axis (goes with the square deadzone).
pub fn anti_deadzone_square(x: f32, y: f32, anti: f32) -> (f32, f32) {
    let anti = anti.clamp(0.0, 0.9);
    if anti <= 0.0 {
        return (x, y);
    }
    let axis = |v: f32| if v == 0.0 { 0.0 } else { v.signum() * (anti + v.abs() * (1.0 - anti)).min(1.0) };
    (axis(x), axis(y))
}

fn shape_one_stick(x: f32, y: f32, c: &crate::profile::StickConfig) -> (f32, f32) {
    if c.square {
        let (x, y) = shape_stick_square(x, y, c.deadzone, c.outer, c.curve);
        anti_deadzone_square(x, y, c.anti_deadzone)
    } else {
        let (x, y) = shape_stick(x, y, c.deadzone, c.outer, c.curve);
        anti_deadzone(x, y, c.anti_deadzone)
    }
}

/// Anti-deadzone: many games ignore the first 10-25 % of stick travel. Start
/// our output at `anti` instead of 0 so the smallest push already clears the
/// game's own deadzone. `anti` is the size of the game's deadzone (0 = off).
pub fn anti_deadzone(x: f32, y: f32, anti: f32) -> (f32, f32) {
    let anti = anti.clamp(0.0, 0.9);
    let mag = (x * x + y * y).sqrt();
    if anti <= 0.0 || mag <= 0.0 {
        return (x, y);
    }
    let out = (anti + mag * (1.0 - anti)).min(1.0);
    (x / mag * out, y / mag * out)
}

/// Trigger: nothing up to `deadzone`, a full press from `outer` on.
pub fn shape_trigger(v: f32, deadzone: f32, outer: f32) -> f32 {
    let outer = outer.clamp(deadzone + 0.01, 1.0);
    if v <= deadzone {
        0.0
    } else {
        ((v - deadzone) / (outer - deadzone).max(0.01)).clamp(0.0, 1.0)
    }
}

/// Apply a profile to a raw state. Pure function: easy to unit test and safe
/// to call from the 1 kHz loop.
pub fn apply(p: &Profile, raw: &PadState) -> PadState {
    let mut s = *raw;
    (s.lx, s.ly) = shape_one_stick(raw.lx, raw.ly, &p.left_stick);
    (s.rx, s.ry) = shape_one_stick(raw.rx, raw.ry, &p.right_stick);
    if p.left_stick.invert_y {
        s.ly = -s.ly;
    }
    if p.right_stick.invert_y {
        s.ry = -s.ry;
    }
    s.l2 = shape_trigger(raw.l2, p.trigger_deadzone, p.trigger_outer);
    s.r2 = shape_trigger(raw.r2, p.trigger_deadzone, p.trigger_outer);

    if !p.remap.is_empty() {
        // Pass 1: remove every remapped source. Pass 2: OR sources into
        // targets. Two passes make swaps (A<->B) work. No allocation: this
        // runs on every input report.
        let mut out = Buttons(raw.buttons.0);
        for (f, t) in &p.remap {
            if let (Some(f), Some(_)) = (button_from_name(f), button_from_name(t)) {
                out.set(f, false);
            }
        }
        for (f, t) in &p.remap {
            if let (Some(f), Some(t)) = (button_from_name(f), button_from_name(t)) {
                if raw.buttons.has(f) {
                    out.set(t, true);
                }
            }
        }
        s.buttons = out;
    }
    s
}

/// Every button name profiles may use, with its aliases.
const BUTTON_NAMES: &[(&str, u32)] = &[
    ("south", Buttons::SOUTH),
    ("cross", Buttons::SOUTH),
    ("a", Buttons::SOUTH),
    ("east", Buttons::EAST),
    ("circle", Buttons::EAST),
    ("b", Buttons::EAST),
    ("west", Buttons::WEST),
    ("square", Buttons::WEST),
    ("x", Buttons::WEST),
    ("north", Buttons::NORTH),
    ("triangle", Buttons::NORTH),
    ("y", Buttons::NORTH),
    ("l1", Buttons::L1),
    ("lb", Buttons::L1),
    ("r1", Buttons::R1),
    ("rb", Buttons::R1),
    ("l3", Buttons::L3),
    ("ls", Buttons::L3),
    ("r3", Buttons::R3),
    ("rs", Buttons::R3),
    ("select", Buttons::SELECT),
    ("create", Buttons::SELECT),
    ("share", Buttons::SELECT),
    ("back", Buttons::SELECT),
    ("start", Buttons::START),
    ("options", Buttons::START),
    ("home", Buttons::HOME),
    ("ps", Buttons::HOME),
    ("guide", Buttons::HOME),
    ("touchpad", Buttons::TOUCHPAD),
    ("l2", Buttons::L2_DIGITAL),
    ("lt", Buttons::L2_DIGITAL),
    ("r2", Buttons::R2_DIGITAL),
    ("rt", Buttons::R2_DIGITAL),
    ("mute", Buttons::MUTE),
    ("up", Buttons::DPAD_UP),
    ("down", Buttons::DPAD_DOWN),
    ("left", Buttons::DPAD_LEFT),
    ("right", Buttons::DPAD_RIGHT),
    ("paddle_l", Buttons::PADDLE_L),
    ("paddle_r", Buttons::PADDLE_R),
    ("fn_l", Buttons::FN_L),
    ("fn_r", Buttons::FN_R),
];

/// Button bit for a name (case-insensitive). Never allocates: the bindings
/// runner calls it for every binding on every input report.
pub fn button_from_name(name: &str) -> Option<u32> {
    BUTTON_NAMES.iter().find(|(n, _)| n.eq_ignore_ascii_case(name)).map(|&(_, b)| b)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn square_deadzone_ignores_sideways_drift_while_pushing_up() {
        // Round: a 0.05 sideways drift at full up still leaks a little x through.
        let (rx, _) = shape_stick(0.05, 1.0, 0.1, 1.0, Curve::Linear);
        assert!(rx.abs() > 0.0);
        // Square: that axis is inside its own deadzone, so x stays 0.
        let (sx, sy) = shape_stick_square(0.05, 1.0, 0.1, 1.0, Curve::Linear);
        assert_eq!(sx, 0.0);
        assert!((sy - 1.0).abs() < 1e-5);
        let (nx, _) = shape_stick_square(-0.55, 0.0, 0.1, 1.0, Curve::Linear);
        assert!((nx + 0.5).abs() < 1e-5);
    }

    #[test]
    fn trigger_outer_reaches_full_early() {
        assert_eq!(shape_trigger(0.01, 0.02, 1.0), 0.0);
        assert!((shape_trigger(0.9, 0.0, 0.9) - 1.0).abs() < 1e-5);
        assert!((shape_trigger(0.5, 0.0, 1.0) - 0.5).abs() < 1e-5);
        assert!((shape_trigger(0.46, 0.02, 0.9) - 0.5).abs() < 1e-3);
    }

    #[test]
    fn deadzone_zeroes_small_input() {
        assert_eq!(shape_stick(0.05, 0.0, 0.1, 1.0, Curve::Linear), (0.0, 0.0));
    }

    #[test]
    fn full_tilt_stays_full() {
        let (x, _) = shape_stick(1.0, 0.0, 0.1, 0.95, Curve::Linear);
        assert!((x - 1.0).abs() < 1e-5);
    }

    #[test]
    fn anti_deadzone_starts_past_the_games_deadzone() {
        // at rest: still exactly zero (no drift is invented)
        assert_eq!(anti_deadzone(0.0, 0.0, 0.2), (0.0, 0.0));
        // the smallest push lands just outside a 20 % game deadzone
        let (x, _) = anti_deadzone(0.01, 0.0, 0.2);
        assert!(x > 0.2 && x < 0.22, "{x}");
        // full tilt stays full, direction is kept
        let (x, y) = anti_deadzone(0.0, -1.0, 0.2);
        assert!(x.abs() < 1e-6 && (y + 1.0).abs() < 1e-6);
        // through the profile: deadzone first, then anti-deadzone
        let mut p = Profile::default();
        p.left_stick.anti_deadzone = 0.15;
        let mut raw = PadState::default();
        raw.lx = 0.03; // inside DXO's own deadzone: stays zero
        assert_eq!(apply(&p, &raw).lx, 0.0);
        raw.lx = 0.2;
        assert!(apply(&p, &raw).lx > 0.15);
    }

    #[test]
    fn button_names_ignore_case() {
        assert_eq!(button_from_name("Cross"), Some(Buttons::SOUTH));
        assert_eq!(button_from_name("PADDLE_L"), Some(Buttons::PADDLE_L));
        assert_eq!(button_from_name("rt"), Some(Buttons::R2_DIGITAL));
        assert_eq!(button_from_name("nope"), None);
        assert_eq!(button_from_name(""), None);
    }

    #[test]
    fn remap_swaps() {
        let mut p = Profile::default();
        p.remap = vec![("cross".into(), "circle".into()), ("circle".into(), "cross".into())];
        let mut raw = PadState::default();
        raw.buttons.set(Buttons::SOUTH, true);
        let s = apply(&p, &raw);
        assert!(s.buttons.has(Buttons::EAST));
        assert!(!s.buttons.has(Buttons::SOUTH));
    }
}
