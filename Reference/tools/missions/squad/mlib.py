# Shared helpers for the squad mission generators beside it (Resources/GoF2Base/events/<key>.gof2mission.bytes).
import json, io, os, sys

LANGS = ["en", "ar", "de", "es", "fr", "hi", "it", "ja", "ko", "nl", "pl", "pt", "ru", "zh"]


def L(en, ar, de, es, fr, hi, it, ja, ko, nl, pl, pt, ru, zh):
    vals = [en, ar, de, es, fr, hi, it, ja, ko, nl, pl, pt, ru, zh]
    assert all(isinstance(v, str) and v for v in vals), en
    return dict(zip(LANGS, vals))


def radio(speaker, text, who=None):
    s = {"type": "radio"}
    if who: s["who"] = who
    s["speaker"] = speaker
    s["text"] = text
    return s


def dialog(*pages):
    return {"type": "dialog", "pages": [{"speaker": sp, "text": t} for sp, t in pages]}


def iff(cond, then, els=None):
    s = {"type": "if", "condition": cond, "then": then}
    if els: s["else"] = els
    return s


def setv(name, value):
    return {"type": "set", "variable": name, "value": str(value)}


def near(what, x, y, z, r):
    return f"distance({what}, {x}, {y}, {z}) >= 0 and distance({what}, {x}, {y}, {z}) < {r}"


def write(key, mission, folder):
    path = os.path.join(folder, key + ".gof2mission.bytes")
    text = json.dumps(mission, ensure_ascii=False, indent=1) + "\n"
    with io.open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    # every translated text has all 14 languages
    def check(v):
        if isinstance(v, dict):
            if "en" in v and isinstance(v["en"], str): assert set(v) == set(LANGS), v["en"]
            else:
                for x in v.values(): check(x)
        elif isinstance(v, list):
            for x in v: check(x)
    check(mission)
    print(path, len(text))
