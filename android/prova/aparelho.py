"""Prova o aplicativo num aparelho ligado ao adb (de verdade ou virtual).

uso: aparelho.py PASTA_DOS_APKS PASTA_DAS_FOTOS

1. A versao de testes, com AparelhoTest: leitor de texto, captura da tela, legendas e tempos.
2. A versao de publicar, encolhida, usada como a pessoa a usa: abrir, ligar pelo atalho da barra, ler outro aplicativo.
"""
import base64, io, pathlib, re, struct, subprocess, sys, threading, time

APP = "com.lnstudios.telatradutor"
apks, photos = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
photos.mkdir(parents=True, exist_ok=True)
failures = []


def adb(*args, binary=False):
    out = subprocess.run(["adb", *args], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=900).stdout
    return out if binary else out.decode("utf-8", "replace")


def shell(command):
    return adb("shell", command)


def find(pattern):
    return str(next(apks.rglob(pattern)))


def check(ok, what):
    print(("ok      " if ok else "FALHOU  ") + what, flush=True)
    if not ok:
        failures.append(what)


def photo(name):
    (photos / f"{name}-{api}.png").write_bytes(adb("exec-out", "screencap -p", binary=True))


def film(name, command, frames=18):
    """O que a tela mostra enquanto o comando corre: a claridade de cada quadro no registro, e os quadros lado a lado numa foto."""
    from PIL import Image, ImageStat
    folder = "/data/local/tmp/filme"
    clock = "$(cut -d' ' -f1 /proc/uptime)"
    said = shell(f"mkdir -p {folder}; echo {clock}; ({command}) >/dev/null & for i in $(seq 1 {frames}); do echo {clock}; screencap {folder}/$i; done; wait")
    times = [float(line) for line in said.split() if re.fullmatch(r"\d+\.\d+", line)]
    strip, seen = None, []
    for i, at in enumerate(times[1:]):
        raw = adb("exec-out", f"cat {folder}/{i + 1}", binary=True)
        wide, tall = struct.unpack("<II", raw[:8])
        picture = Image.frombuffer("RGBA", (wide, tall), raw[len(raw) - wide * tall * 4:], "raw", "RGBA", 0, 1).convert("RGB")
        seen.append((at - times[0], ImageStat.Stat(picture.convert("L")).mean[0]))
        picture = picture.resize((150, 150 * tall // wide))
        strip = strip or Image.new("RGB", (154 * len(times[1:]), picture.height), (255, 0, 255))
        strip.paste(picture, (154 * i, 0))
    strip.save(photos / f"filme-{name}-{api}.png")
    print(f"{name}, segundos e claridade de cada quadro:", "  ".join(f"{at:.2f} {light:.0f}" for at, light in seen), flush=True)
    return seen


def screen():
    """O que ha escrito na tela, para os leitores de tela."""
    for _ in range(4):
        shell("rm -f /sdcard/tela.xml; uiautomator dump /sdcard/tela.xml")
        text = shell("cat /sdcard/tela.xml")
        if "<hierarchy" in text:
            return text
        time.sleep(1)
    return ""


def tap(label):
    found = re.search(r'<node[^>]*(?:text|content-desc)="' + label + r'[^"]*"[^>]*bounds="\[(\d+),(\d+)\]\[(\d+),(\d+)\]"', screen())
    if not found:
        return False
    left, top, right, bottom = map(int, found.groups())
    shell(f"input tap {(left + right) // 2} {(top + bottom) // 2}")
    return True


def wait(what, ready, seconds):
    end = time.time() + seconds
    while time.time() < end:
        if ready():
            return check(True, what)
        time.sleep(1.5)
    check(False, what)


def home():
    """A tela de inicio do aparelho, na frente de verdade: num aparelho lento ela demora a chegar."""
    shell("input keyevent KEYCODE_HOME")
    for _ in range(40):
        if any("ResumedActivity" in line and "auncher" in line for line in shell("dumpsys activity activities").splitlines()):
            return
        time.sleep(.3)


api = int(shell("getprop ro.build.version.sdk"))
print("Android", shell("getprop ro.build.version.release").strip(), "API", api)

# ---- a versao de testes ----
print(adb("install", "-r", "-t", find("app-x86_64-debug.apk")).strip())
print(adb("install", "-r", "-t", find("app-debug-androidTest.apk")).strip())
shell("logcat -G 8M; logcat -c")
# Quem usa o processador enquanto a tela e lida: num aparelho virtual, quase tudo e o desenho feito sem placa de video.
loads, over = [], threading.Event()
def sample():
    while not over.wait(9):
        lines = [" ".join(line.split()) for line in shell("top -b -n 1 -m 6 -q -o %CPU,ARGS -s 1").splitlines() if line.strip()]
        loads.append("  ".join(line[:46] for line in lines if re.match(r"[\d.]+ ", line)))
watcher = threading.Thread(target=sample, daemon=True)
watcher.start()
result = shell(f"am instrument -w {APP}.test/androidx.test.runner.AndroidJUnitRunner")
over.set()
watcher.join(20)
print(result)
print("processador, uma linha a cada 10 s:", *loads, sep="\n  ")
check("OK (" in result, "testes no aparelho")
adb("pull", f"/sdcard/Android/data/{APP}/files/provas/.", str(photos))

# ---- a versao de publicar ----
adb("uninstall", APP)
print(adb("install", "-r", find("app-x86_64-release.apk")).strip())
for operation in ("SYSTEM_ALERT_WINDOW", "PROJECT_MEDIA"):
    shell(f"appops set {APP} {operation} allow")
if api >= 33:
    shell(f"pm grant {APP} android.permission.POST_NOTIFICATIONS")
shell("logcat -b crash -c")
# A abertura da empresa, do toque no icone ate a tela inicial. A segunda vez e mais curta.
# Outro aplicativo, para comparar: o que aparece nele tambem e do aparelho virtual.
shell("am force-stop com.android.settings; input keyevent KEYCODE_HOME")
time.sleep(3)
film("outro-aplicativo", "am start -a android.settings.SETTINGS")
for name in ("abertura", "abertura-de-novo"):
    shell(f"am force-stop {APP}; input keyevent KEYCODE_HOME; logcat -b events -c")
    time.sleep(3)
    seen = film(name, f"am start -n {APP}/.MainActivity")
    # No tema claro nada na abertura e escuro: preto e o aplicativo na frente sem ter desenhado nada.
    check(min(light for _, light in seen) > 40, f"{name}: nenhuma tela preta antes da marca")
    timing = shell(f"dumpsys gfxinfo {APP} framestats").split("---PROFILEDATA---")
    if len(timing) > 1:
        rows = [line.strip(",").split(",") for line in timing[1].strip().splitlines()]
        names, rows = rows[0], [row for row in rows[1:] if len(row) == len(rows[0])]
        at = lambda row, name: int(row[names.index(name)]) / 1e6
        print("primeiros quadros, em ms (comeco, na thread das telas, no desenho):", "  ".join(f"{at(row, 'IntendedVsync') - at(rows[0], 'IntendedVsync'):.0f} {at(row, 'SyncQueued') - at(row, 'IntendedVsync'):.0f} {at(row, 'FrameCompleted') - at(row, 'SyncQueued'):.0f}" for row in rows[:12]))
    if name == "abertura":
        # Quem acabou de instalar encontra os termos, e so depois deles o aplicativo.
        wait("os termos aparecem na primeira vez", lambda: "Concordar" in screen(), 20)
        photo("termos")
        check("Leitor" not in screen(), "sem concordar, o aplicativo nao comeca")
        tap("Concordar")
        wait("depois de concordar, a tela inicial", lambda: "Leitor" in screen(), 15)
    print(shell(f"logcat -b events -d -v monotonic | grep -i 'wm_\\|splash\\|viewroot' | grep {APP} | cut -c1-200 | head -30"))
    print(shell("logcat -d -v monotonic -t 2500 | grep -i 'Displayed\\|Skipped\\|Davey\\|StartingWindow\\|splash' | cut -c1-200 | tail -30"))
shell(f"am force-stop {APP}")
home()
time.sleep(1)
opened = shell(f"am start -W -n {APP}/.MainActivity")
print("abrir do zero:", re.findall(r"TotalTime: (\d+)", opened), "ms")
time.sleep(6)
photo("inicio")
check("Leitor" in screen(), "a tela inicial aparece")
home()
time.sleep(1)
again = shell(f"am start -W -n {APP}/.MainActivity")
print("voltar ao aplicativo:", re.findall(r"TotalTime: (\d+)", again), "ms")

# O texto selecionado em outro aplicativo. A primeira vez baixa o idioma.
shell(f"am start -n {APP}/.SelectionActivity -a android.intent.action.PROCESS_TEXT -t text/plain --es android.intent.extra.PROCESS_TEXT 'The lighthouse keeper climbed the stairs every night.'")
def selected():
    text = screen()
    if "Baixar" in text:
        tap("Baixar")
    return "farol" in text
wait("texto selecionado traduzido", selected, 120)
photo("selecao")
shell("input keyevent KEYCODE_BACK")

# Ligar pelo atalho da barra, por cima de outro aplicativo.
shell(f"am start -n {APP}.test/com.lnstudios.telatradutor.prova.PaginaActivity --ez quadrinho true")
time.sleep(2)
def on():
    return "ScreenService" in shell(f"dumpsys activity services {APP}")
print(shell(f"cmd statusbar add-tile {APP}/.screen.TileSwitch; cmd statusbar expand-settings").strip())
time.sleep(4)
print(shell(f"cmd statusbar click-tile {APP}/.screen.TileSwitch").strip())
wait("a traducao liga pelo atalho", on, 20)
if not on():
    print(shell("logcat -d -t 400 | grep -i 'tile\\|telatradutor\\|AndroidRuntime' | tail -40"))
    # Pelo botao do aplicativo, como quase todo mundo liga.
    shell("cmd statusbar collapse")
    shell(f"am start -n {APP}/.MainActivity")
    time.sleep(3)
    tap("Ligar")
    wait("a traducao liga pelo botao do aplicativo", on, 20)
    shell(f"am start -n {APP}.test/com.lnstudios.telatradutor.prova.PaginaActivity --ez quadrinho true")
time.sleep(9)
shell("cmd statusbar collapse")
time.sleep(4)
photo("publicar-quadrinho")
shell(f"am start -n {APP}.test/com.lnstudios.telatradutor.prova.PaginaActivity --ez quadrinho false")
time.sleep(5)
photo("publicar-artigo")
print("memoria:", re.findall(r"TOTAL PSS:\s+(\d+)|TOTAL\s+(\d+)", shell(f"dumpsys meminfo {APP}"))[:1])
shell(f"am start -n {APP}/.MainActivity")
time.sleep(2)
tap("Histórico")
time.sleep(1.5)
history = screen()
check("farol" in history or "mapa" in history, "o que foi traduzido na tela esta no historico")
photo("historico")

crashes = shell("logcat -b crash -d")
check("com.lnstudios" not in crashes, "nada fechou sozinho")
if "com.lnstudios" in crashes:
    print(crashes[-6000:])

# ---- medidas e fotos no registro ----
print(shell("logcat -d -s prova:I | cut -c1-420"))
try:
    from PIL import Image
    for path in sorted(photos.glob("*.png")):
        image = Image.open(path).convert("RGB")
        image.thumbnail((2800, 400) if path.stem.startswith("filme") else (540, 1200))
        data = io.BytesIO()
        image.save(data, "JPEG", quality=62)
        print(f"FOTO {path.stem}")
        text = base64.b64encode(data.getvalue()).decode()
        for i in range(0, len(text), 4000):
            print("|" + text[i:i + 4000])
        print("FIM", flush=True)
except ImportError:
    pass

print("\nfalhas:", failures or "nenhuma")
sys.exit(bool(failures))
