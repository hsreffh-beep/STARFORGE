"""Run the Windows player hover regression and keep the four screenshots in the output directory."""
import argparse
import ctypes
from ctypes import wintypes
from datetime import datetime
from pathlib import Path
import re
import subprocess
import time


def player_window(user, pid):
    handles = []

    @ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    def visit(hwnd, _):
        owner = wintypes.DWORD()
        user.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
        if owner.value == pid and user.IsWindowVisible(hwnd):
            handles.append(hwnd)
        return True

    user.EnumWindows(visit, 0)
    return handles[-1] if handles else None


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--player", type=Path, default=Path(__file__).resolve().parents[1] / "Build/STARFORGE.exe")
    parser.add_argument("--out", type=Path, default=Path("D:/STARFORGE_work") / datetime.now().strftime("hover_%Y%m%d_%H%M%S"))
    args = parser.parse_args()
    out = args.out.resolve()
    out.mkdir(parents=True, exist_ok=False)
    log = out / "player.log"
    print(out, flush=True)
    user = ctypes.windll.user32
    user.SetProcessDPIAware()
    original = wintypes.POINT()
    user.GetCursorPos(ctypes.byref(original))
    player = subprocess.Popen([str(args.player.resolve()), "-sfstation", "-sfpolishcheck", "-sfhovercheck",
                               "-sfshotdir", str(out), "-logFile", str(log)])
    last = None
    stages = set()
    deadline = time.monotonic() + 210
    try:
        while player.poll() is None:
            if time.monotonic() > deadline:
                raise TimeoutError("Hover regression timed out")
            text = log.read_text(encoding="utf-8", errors="replace") if log.exists() else ""
            for name, x, y in re.findall(r"hover pointer (\w+) (\d+) (\d+)", text):
                if name in stages:
                    continue
                handle = player_window(user, player.pid)
                if handle:
                    point = wintypes.POINT(int(x), int(y))
                    if not user.ClientToScreen(handle, ctypes.byref(point)) or not user.SetCursorPos(point.x, point.y):
                        raise RuntimeError("Could not move the cursor into the test player")
                    last = (point.x, point.y)
                    stages.add(name)
                    print(name, x, y, flush=True)
            time.sleep(0.1)
    finally:
        if player.poll() is None:
            player.terminate()
            player.wait()
        now = wintypes.POINT()
        user.GetCursorPos(ctypes.byref(now))
        if last == (now.x, now.y):
            user.SetCursorPos(original.x, original.y)
    text = log.read_text(encoding="utf-8", errors="replace")
    errors = re.findall(r"^.*(?:hover mismatch|STARFORGE hover check:|Exception:).*", text, re.MULTILINE)
    expected = {"window", "cracked", "item", "inventory"}
    if player.returncode or errors or stages != expected or any(not (out / f"hover_{s}.png").exists() for s in expected):
        raise SystemExit("\n".join(errors) or "The player did not capture all four hover states")


if __name__ == "__main__":
    main()
