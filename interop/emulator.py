"""Runs the device tests against the Windows app's code on this computer. Used by the workflow."""
import base64, json, os, subprocess, sys, threading, time
dll, debug, tests, out, release = sys.argv[1:6]
os.makedirs(out, exist_ok=True)
adb = lambda *a, **k: subprocess.run(["adb", *a], text=True, capture_output=True, **k).stdout
lines = []
pc = subprocess.Popen(["dotnet", dll, "PC", out + "/pc", "45820", "loopback"], stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True)
def read():
    for l in pc.stdout:
        lines.append(l.strip()); print("PC:", l.strip()[:200], flush=True)
        # the phone has sent its file: send it back
        if l.startswith("IN Done"): say("send " + os.path.abspath(out + "/pc/in/from phone.bin"))
def say(s): pc.stdin.write(s + "\n"); pc.stdin.flush()
threading.Thread(target=read, daemon=True).start()
def wait(start, seconds=30):
    for _ in range(seconds * 10):
        for l in lines:
            if l.startswith(start): return l
        time.sleep(.1)
    raise SystemExit("No " + start)
wait("READY"); say("visible on"); say("qr")
q = wait("QR ")[3 + len("FILELEAP1:"):]
o = json.loads(base64.urlsafe_b64decode(q + "=" * (-len(q) % 4)))
o["a"] = ["10.0.2.2"]          # this computer, as the emulator sees it
qr = "FILELEAP1:" + base64.urlsafe_b64encode(json.dumps(o, separators=(",", ":")).encode()).decode().rstrip("=")
# the slow emulator's own launcher must not cover the screen with "isn't responding"
adb("shell", "settings", "put", "global", "hide_error_dialogs", "1"); adb("shell", "am", "force-stop", "com.google.android.apps.nexuslauncher")
adb("install", "-r", "-g", debug); adb("install", "-r", tests)
r = adb("shell", "am", "instrument", "-w", "-e", "qr", "'" + qr + "'", "com.polemarxos.fileleap.test/androidx.test.runner.AndroidJUnitRunner")
print(r)
adb("pull", "/sdcard/Android/data/com.polemarxos.fileleap/files/missing.png", out + "/missing.png")
open(out + "/logcat.txt", "w").write(adb("logcat", "-d", "-v", "time"))
ok = "OK (" in r and "FAILURES" not in r
print("PC OUT:", [l for l in lines if l.startswith("OUT")])
# the released build (shrunk code) opens
adb("uninstall", "com.polemarxos.fileleap"); adb("uninstall", "com.polemarxos.fileleap.test")
print(adb("install", "-r", release)); adb("logcat", "-c")
adb("shell", "am", "start", "-W", "-n", "com.polemarxos.fileleap/.MainActivity"); time.sleep(8)
open(out + "/release.png", "wb").write(subprocess.run(["adb", "exec-out", "screencap", "-p"], capture_output=True).stdout)
log = adb("logcat", "-d", "-v", "time"); open(out + "/logcat-release.txt", "w").write(log)
alive = adb("shell", "pidof", "com.polemarxos.fileleap").strip()
print("release pid:", alive)
if "FATAL EXCEPTION" in log or not alive: ok = False; print("The released build crashed")
pc.kill()
sys.exit(0 if ok else 1)
