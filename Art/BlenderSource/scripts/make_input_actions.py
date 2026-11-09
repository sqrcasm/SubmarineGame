"""Writes Assets/Settings/Input/SubGameControls.inputactions (new Input System JSON) with deterministic ids.
Maps: Player (on foot / swimming), Submarine (piloting). Run with any Python 3."""
import json
import os
import uuid

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Settings", "Input", "SubGameControls.inputactions")
NS = uuid.UUID("6c1f0a52-8f5e-4d0b-9a8f-3b7b2c4e5d61")


def gid(*parts):
    return str(uuid.uuid5(NS, "/".join(parts)))


def action(m, name, typ, ctrl=None):
    a = {"name": name, "type": typ, "id": gid(m, name), "expectedControlType": ctrl or ("Button" if typ == "Button" else ""),
         "processors": "", "interactions": "", "initialStateCheck": typ != "Button"}
    return a


def bind(m, act, path, groups="Keyboard&Mouse", name="", processors="", composite=False, part=False, idx=0):
    return {"name": name, "id": gid(m, act, path, name, str(idx)), "path": path, "interactions": "", "processors": processors,
            "groups": groups, "action": act, "isComposite": composite, "isPartOfComposite": part}


def wasd(m, act, gp_path, gp_proc=""):
    b = [bind(m, act, "2DVector", groups="", name="WASD", composite=True)]
    for nm, key in (("up", "w"), ("down", "s"), ("left", "a"), ("right", "d")):
        b.append(bind(m, act, f"<Keyboard>/{key}", name=nm, part=True))
    for nm, key in (("up", "upArrow"), ("down", "downArrow"), ("left", "leftArrow"), ("right", "rightArrow")):
        b.append(bind(m, act, f"<Keyboard>/{key}", name=nm, part=True, idx=1))
    b.append(bind(m, act, gp_path, groups="Gamepad", processors=gp_proc))
    return b


def axis(m, act, neg, pos, gp_neg=None, gp_pos=None, gp_axis=None, name="Keys"):
    b = [bind(m, act, "1DAxis", groups="", name=name, composite=True),
         bind(m, act, neg, name="negative", part=True),
         bind(m, act, pos, name="positive", part=True)]
    if gp_neg and gp_pos:
        b += [bind(m, act, "1DAxis", groups="", name="Gamepad", composite=True, idx=2),
              bind(m, act, gp_neg, groups="Gamepad", name="negative", part=True, idx=2),
              bind(m, act, gp_pos, groups="Gamepad", name="positive", part=True, idx=2)]
    if gp_axis:
        b.append(bind(m, act, gp_axis, groups="Gamepad", idx=3))
    return b


P = "Player"
player = {
    "name": P, "id": gid(P),
    "actions": [action(P, "Move", "Value", "Vector2"), action(P, "Look", "Value", "Vector2"), action(P, "Jump", "Button"),
                action(P, "Sprint", "Button"), action(P, "Interact", "Button"), action(P, "Drop", "Button"),
                action(P, "Ascend", "Button"), action(P, "Descend", "Button"), action(P, "Pause", "Button"),
                action(P, "Wrist", "Button"), action(P, "Flare", "Button")],
    "bindings": wasd(P, "Move", "<Gamepad>/leftStick")
    # Gamepad look is scaled once, in DiverController (deg/s); the old x12 processor on top of it made the stick ~12x too fast.
    + [bind(P, "Look", "<Pointer>/delta"), bind(P, "Look", "<Gamepad>/rightStick", groups="Gamepad", processors="StickDeadzone(min=0.12,max=0.95)")]
    + [bind(P, "Jump", "<Keyboard>/space"), bind(P, "Jump", "<Gamepad>/buttonSouth", groups="Gamepad")]
    + [bind(P, "Sprint", "<Keyboard>/leftShift"), bind(P, "Sprint", "<Gamepad>/leftStickPress", groups="Gamepad")]
    + [bind(P, "Interact", "<Keyboard>/e"), bind(P, "Interact", "<Gamepad>/buttonWest", groups="Gamepad")]
    # Gamepad Drop is on the d-pad: B is also "descend" while swimming and used to drop the carried scrap.
    + [bind(P, "Drop", "<Keyboard>/g"), bind(P, "Drop", "<Gamepad>/dpad/down", groups="Gamepad")]
    + [bind(P, "Ascend", "<Keyboard>/space"), bind(P, "Ascend", "<Gamepad>/buttonSouth", groups="Gamepad")]
    + [bind(P, "Descend", "<Keyboard>/leftCtrl"), bind(P, "Descend", "<Keyboard>/c"), bind(P, "Descend", "<Gamepad>/buttonEast", groups="Gamepad")]
    + [bind(P, "Pause", "<Keyboard>/escape"), bind(P, "Pause", "<Gamepad>/start", groups="Gamepad")]
    # Milestone 3: held to raise the left forearm and read the bail-out bottle's wrist gauge.
    + [bind(P, "Wrist", "<Keyboard>/x"), bind(P, "Wrist", "<Gamepad>/dpad/up", groups="Gamepad")]
    # Milestone 4: strike a flare from the belt pouch and toss it a couple of metres ahead (Y: free on foot; the helm's
    # lights are on Y only in the Submarine map).
    + [bind(P, "Flare", "<Keyboard>/f"), bind(P, "Flare", "<Gamepad>/buttonNorth", groups="Gamepad")],
}

S = "Submarine"
sub = {
    "name": S, "id": gid(S),
    "actions": [action(S, "Throttle", "Value", "Axis"), action(S, "Yaw", "Value", "Axis"), action(S, "Pitch", "Value", "Axis"),
                action(S, "Vertical", "Value", "Axis"), action(S, "Lights", "Button"), action(S, "Exit", "Button"),
                action(S, "Sonar", "Button"), action(S, "ReleaseClamps", "Button")],
    "bindings": axis(S, "Throttle", "<Keyboard>/s", "<Keyboard>/w", gp_axis="<Gamepad>/leftStick/y")
    + axis(S, "Yaw", "<Keyboard>/a", "<Keyboard>/d", gp_axis="<Gamepad>/leftStick/x")
    + axis(S, "Pitch", "<Keyboard>/f", "<Keyboard>/r", gp_neg="<Gamepad>/dpad/down", gp_pos="<Gamepad>/dpad/up")
    + axis(S, "Vertical", "<Keyboard>/leftCtrl", "<Keyboard>/space", gp_neg="<Gamepad>/leftTrigger", gp_pos="<Gamepad>/rightTrigger")
    + [bind(S, "Lights", "<Keyboard>/l"), bind(S, "Lights", "<Gamepad>/buttonNorth", groups="Gamepad")]
    + [bind(S, "Exit", "<Keyboard>/e"), bind(S, "Exit", "<Gamepad>/buttonWest", groups="Gamepad")]
    + [bind(S, "Sonar", "<Keyboard>/q"), bind(S, "Sonar", "<Gamepad>/rightShoulder", groups="Gamepad")]
    # Held at the helm (0.6 s) to release the docking clamps (playtest PT-002: the only way was a lever out of reach).
    + [bind(S, "ReleaseClamps", "<Keyboard>/c"), bind(S, "ReleaseClamps", "<Gamepad>/leftShoulder", groups="Gamepad")],
}

asset = {
    "version": 1,
    "name": "SubGameControls",
    "maps": [player, sub],
    "controlSchemes": [
        {"name": "Keyboard&Mouse", "bindingGroup": "Keyboard&Mouse",
         "devices": [{"devicePath": "<Keyboard>", "isOptional": False, "isOR": False}, {"devicePath": "<Mouse>", "isOptional": False, "isOR": False}]},
        {"name": "Gamepad", "bindingGroup": "Gamepad", "devices": [{"devicePath": "<Gamepad>", "isOptional": False, "isOR": False}]},
    ],
}
os.makedirs(os.path.dirname(OUT), exist_ok=True)
with open(OUT, "w", encoding="utf-8") as f:
    json.dump(asset, f, indent=4)
print("wrote", OUT)
