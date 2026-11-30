// ZoomBridge: steruje spotkaniem Zoom przez Windows UI Automation (bez skrótów klawiszowych).
// Protokół (stdin/stdout, UTF-8, jedna linia na polecenie):  "<id> <polecenie> [argument]"  ->  "<id> {json}"
// Polecenia: state | do <akcja> [arg] | dump [regex klasy okna] | ping
// Zoom przy kliknięciu przez UIA przejmuje fokus — FocusGuard natychmiast oddaje go poprzedniemu oknu.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;

static class N {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr h, bool alt);
  public delegate bool EP(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EP f, IntPtr l);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out PT p);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
  [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
  public struct PT { public int X, Y; }
  public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr p);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  // Przywraca okno na pierwszy plan; Windows blokuje to procesom w tle, więc kilka metod po kolei.
  public static void Activate(IntPtr target, IntPtr current) {
    if (SetForegroundWindow(target) && GetForegroundWindow() == target) return;
    mouse_event(0x0001 /*MOVE*/, 0, 0, 0, UIntPtr.Zero); // "puste" wejście odblokowuje SetForegroundWindow
    if (SetForegroundWindow(target) && GetForegroundWindow() == target) return;
    uint me = GetCurrentThreadId(), ft = GetWindowThreadProcessId(current, IntPtr.Zero), tt = GetWindowThreadProcessId(target, IntPtr.Zero);
    AttachThreadInput(me, ft, true); AttachThreadInput(me, tt, true);
    BringWindowToTop(target); SetForegroundWindow(target);
    AttachThreadInput(me, tt, false); AttachThreadInput(me, ft, false);
    if (GetForegroundWindow() != target) SwitchToThisWindow(target, true);
  }
  public static string Cls(IntPtr h) { var sb = new StringBuilder(256); GetClassName(h, sb, 256); return sb.ToString(); }
  public static void Esc(IntPtr h) { PostMessage(h, 0x0100, (IntPtr)0x1B, (IntPtr)0x00010001); PostMessage(h, 0x0101, (IntPtr)0x1B, unchecked((IntPtr)(int)0xC0010001)); }
}

class Win { public IntPtr H; public string Cls; public AutomationElement El; }

// MSAA (IAccessible) — niektóre menu Zooma reagują tylko na accDoDefaultAction.
static class Msaa {
  [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h, uint id, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object o);
  [DllImport("oleacc.dll")] static extern int AccessibleChildren(Accessibility.IAccessible p, int start, int count, [Out] object[] kids, out int got);
  public class Item {
    public string Name; Accessibility.IAccessible acc; object child;
    public Item(string n, Accessibility.IAccessible a, object c) { Name = n; acc = a; child = c; }
    public void Do() { acc.accDoDefaultAction(child); }
  }
  // Liście drzewa (elementy bez dzieci) z niepustą nazwą, w kolejności dokumentu.
  public static List<Item> Items(IntPtr hwnd) {
    var r = new List<Item>();
    try {
      var iid = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71"); object o;
      if (AccessibleObjectFromWindow(hwnd, 0xFFFFFFFC, ref iid, out o) != 0 || o == null) return r;
      Walk((Accessibility.IAccessible)o, 0, r);
    } catch {}
    return r;
  }
  static void Walk(Accessibility.IAccessible acc, int d, List<Item> r) {
    if (d > 12 || r.Count > 300) return;
    int n = 0; try { n = acc.accChildCount; } catch {}
    if (n <= 0) return;
    var kids = new object[n]; int got;
    if (AccessibleChildren(acc, 0, n, kids, out got) != 0) return;
    for (int i = 0; i < got; i++) {
      var k = kids[i];
      var ka = k as Accessibility.IAccessible;
      if (ka != null) {
        int cn = 0; try { cn = ka.accChildCount; } catch {}
        if (cn > 0) { Walk(ka, d + 1, r); continue; }
        string name = null; try { name = ka.get_accName(0); } catch {}
        if (!string.IsNullOrEmpty(name)) r.Add(new Item(name, ka, 0));
      } else {
        string name = null; try { name = acc.get_accName(k); } catch {}
        if (!string.IsNullOrEmpty(name)) r.Add(new Item(name, acc, k));
      }
    }
  }
}
class Hit { public AutomationElement El; public string Name; public ControlType Type; public Win W; }

static class Z {
  // --- Rozpoznawanie przycisków (skróty w nazwach są niezależne od języka; resztę rozpoznajemy po PL/EN) ---
  public static readonly Regex Mute = new Regex(@"Alt\+A\b"), Video = new Regex(@"Alt\+V\b"), Share = new Regex(@"Alt\+S\b"),
    Leave = new Regex(@"Alt\+Q\b"), Participants = new Regex(@"Alt\+U\b"), Chat = new Regex(@"Alt\+H\b"),
    Reactions = new Regex(@"Ctrl\+Shift\+Y"), MuteAllBtn = new Regex(@"\(Alt\+M\)");
  public static readonly Regex IsMuted = new Regex(@"^(Wyłącz wyciszenie|Anuluj wyciszenie|Unmute)", RegexOptions.IgnoreCase),
    NoAudio = new Regex(@"^(Dołącz do (audio|dźwięku)|Połącz audio|Join Audio)", RegexOptions.IgnoreCase),
    VideoOff = new Regex(@"^(Rozpocznij|Włącz|Start)", RegexOptions.IgnoreCase),
    HandUp = new Regex(@"^(Opuść rękę|Lower Hand)", RegexOptions.IgnoreCase),
    HandAny = new Regex(@"^(Podnieś rękę|Opuść rękę|Raise Hand|Lower Hand)", RegexOptions.IgnoreCase),
    StopShare = new Regex(@"^(Zatrzymaj|Zakończ|Stop)\b.*\(Alt\+S\)|^(Stop Share|Zakończ udostępnianie)$", RegexOptions.IgnoreCase),
    StopRec = new Regex(@"^(Zatrzymaj nagrywanie|Stop Recording)", RegexOptions.IgnoreCase),
    PauseRec = new Regex(@"^(Wstrzymaj nagrywanie|Wznów nagrywanie|Pause Recording|Resume Recording)", RegexOptions.IgnoreCase),
    RecordBtn = new Regex(@"^(Nagrywaj|Nagraj|Record)(\b|,|$)(?!.*(Zatrzymaj|Stop))", RegexOptions.IgnoreCase),
    // Wskaźnik trwającego nagrywania w górnym pasku: "Otwórz wyskakujące okienko nagrywanie, Nagrywanie na komputerze jest włączone".
    RecIndicator = new Regex(@"wyskakujące okienko nagrywani|recording pop-?up|Nagrywanie (na komputerze|w chmurze) jest|Recording (on this computer|to the cloud) is", RegexOptions.IgnoreCase),
    RecordHere = new Regex(@"^(Nagrywaj na tym komputerze|Nagraj na tym komputerze|Record on this Computer)", RegexOptions.IgnoreCase),
    MoreMenu = new Regex(@"^(Więcej sterowników spotkania|More meeting controls|More)$", RegexOptions.IgnoreCase),
    ViewMenu = new Regex(@"^(Wyświetl opcje|Widok|View)(,|$)", RegexOptions.IgnoreCase),
    FullScreen = new Regex(@"(pełn\w* ekran|full ?screen)", RegexOptions.IgnoreCase),
    Speaker = new Regex(@"^(Mówca|Speaker)(,|$)", RegexOptions.IgnoreCase),
    Gallery = new Regex(@"^(Galeria|Gallery)(,|$)", RegexOptions.IgnoreCase),
    LeaveBtn = new Regex(@"^(Opuść spotkanie|Opuść|Leave Meeting|Leave)$", RegexOptions.IgnoreCase),
    EndAllBtn = new Regex(@"^(Zakończ spotkanie dla wszystkich|End Meeting for All)", RegexOptions.IgnoreCase),
    YesBtn = new Regex(@"^(Tak|Yes|Kontynuuj|Continue|OK)$", RegexOptions.IgnoreCase),
    ShareBtn = new Regex(@"^(Udostępnij|Share)$", RegexOptions.IgnoreCase);

  static readonly string[] SkipCls = { "ZPPTMainFrmWndClassEx", "acc_notify", "notification_app_bar", "MonitorNumberIndicatorWnd", "ZPToolBarParentWndClass", "ZPSettingWndClass" };
  static HashSet<int> pids = new HashSet<int>(); static DateTime pidsAt = DateTime.MinValue;
  static readonly TreeWalker RW = TreeWalker.RawViewWalker;

  public static HashSet<int> Pids() {
    if ((DateTime.Now - pidsAt).TotalSeconds > 3) { pids = new HashSet<int>(Process.GetProcessesByName("Zoom").Select(p => p.Id)); pidsAt = DateTime.Now; }
    return pids;
  }
  public static bool IsZoom(IntPtr h) { uint p; N.GetWindowThreadProcessId(h, out p); return Pids().Contains((int)p); }

  // Widoczne okna Zoom (bez głównego okna aplikacji). Okno udostępniania pomijamy, chyba że o nie proszą.
  public static List<Win> Wins(bool includeShareDialog = false) {
    var ps = Pids(); var r = new List<Win>();
    if (ps.Count == 0) return r;
    N.EnumWindows((h, l) => {
      uint p; N.GetWindowThreadProcessId(h, out p);
      if (ps.Contains((int)p) && N.IsWindowVisible(h)) {
        var c = N.Cls(h);
        if (!SkipCls.Any(s => c.Contains(s)) && (includeShareDialog || c != "ZPShareEntranceClass")) r.Add(new Win { H = h, Cls = c });
      }
      return true;
    }, IntPtr.Zero);
    return r;
  }
  public static IntPtr MainWindow() {
    var ps = Pids(); IntPtr found = IntPtr.Zero;
    N.EnumWindows((h, l) => {
      uint p; N.GetWindowThreadProcessId(h, out p);
      if (ps.Contains((int)p) && N.Cls(h) == "ZPPTMainFrmWndClassEx") { found = h; return false; }
      return true;
    }, IntPtr.Zero);
    return found;
  }
  public static IntPtr Meeting() {
    var ps = Pids(); IntPtr found = IntPtr.Zero;
    N.EnumWindows((h, l) => {
      uint p; N.GetWindowThreadProcessId(h, out p);
      if (ps.Contains((int)p) && N.Cls(h) == "ConfMultiTabContentWndClass" && (N.IsWindowVisible(h) || N.IsIconic(h))) { found = h; return false; }
      return true;
    }, IntPtr.Zero);
    return found;
  }
  static AutomationElement El(Win w) { if (w.El == null) w.El = AutomationElement.FromHandle(w.H); return w.El; }

  // Jedno zapytanie międzyprocesowe zwraca całe poddrzewo (widok surowy) z nazwami i typami w pamięci podręcznej.
  // Zoom czasem ukrywa przyciski w widoku "Control", dlatego zawsze widok surowy.
  static CacheRequest Cache() {
    var cr = new CacheRequest { TreeFilter = Automation.RawViewCondition, AutomationElementMode = AutomationElementMode.Full };
    cr.Add(AutomationElement.NameProperty); cr.Add(AutomationElement.ControlTypeProperty);
    return cr;
  }
  public static List<Hit> All(AutomationElement root, Win w, TreeScope scope = TreeScope.Descendants, Condition cond = null) {
    var r = new List<Hit>(); AutomationElementCollection all;
    try { using (Cache().Activate()) all = root.FindAll(scope, cond ?? Condition.TrueCondition); } catch { return r; }
    foreach (AutomationElement e in all) {
      try { r.Add(new Hit { El = e, Name = e.Cached.Name ?? "", Type = e.Cached.ControlType, W = w }); } catch {}
    }
    return r;
  }
  public static IEnumerable<Hit> Walk(Win w, Stopwatch sw, int budgetMs) {
    AutomationElement root; try { root = El(w); } catch { return new List<Hit>(); }
    return All(root, w);
  }
  public static Hit First(AutomationElement root, Win w, Condition cond) {
    try { using (Cache().Activate()) { var e = root.FindFirst(TreeScope.Descendants, cond); if (e != null) return new Hit { El = e, Name = e.Cached.Name ?? "", Type = e.Cached.ControlType, W = w }; } } catch {}
    return null;
  }
  public static AutomationElement Root(Win w) { return El(w); }
  public static Hit Find(Func<Hit, bool> pred, Func<Win, bool> winFilter = null, int budgetMs = 1500, bool share = false) {
    var sw = Stopwatch.StartNew();
    foreach (var w in Wins(share)) {
      if (winFilter != null && !winFilter(w)) continue;
      foreach (var h in Walk(w, sw, budgetMs)) if (pred(h)) return h;
    }
    return null;
  }
  public static Hit Btn(Regex rx, Func<Win, bool> wf = null) {
    return Find(h => (h.Type == ControlType.Button || h.Type == ControlType.MenuItem || h.Type == ControlType.SplitButton) && rx.IsMatch(h.Name), wf);
  }

  // --- Pamięć znalezionych przycisków ---
  // Dostawca UIA Zooma odpowiada ~15 ms na element, więc pełny skan paska trwa ~1 s.
  // Zapamiętujemy elementy i przy użyciu sprawdzamy tylko ich aktualną nazwę (jedno zapytanie).
  class Role { public string Key; public Regex Rx; public bool Menu; }
  static readonly RegexOptions IC = RegexOptions.IgnoreCase;
  static readonly Role[] Roles = {
    // Najpierw przyciski "zatrzymaj", bo mają te same skróty co "rozpocznij" (np. Alt+S).
    new Role { Key = "stopshare", Rx = StopShare }, new Role { Key = "recind", Rx = RecIndicator },
    new Role { Key = "audio", Rx = new Regex(@"Alt\+A\b|^(Dołącz do (audio|dźwięku)|Połącz audio|Join Audio)", IC) },
    new Role { Key = "video", Rx = Video }, new Role { Key = "hand", Rx = HandAny },
    new Role { Key = "participants", Rx = Participants }, new Role { Key = "chat", Rx = Chat },
    new Role { Key = "react", Rx = Reactions }, new Role { Key = "share", Rx = Share }, new Role { Key = "leave", Rx = Leave },
    new Role { Key = "view", Rx = ViewMenu, Menu = true }, new Role { Key = "more", Rx = MoreMenu, Menu = true },
    new Role { Key = "record", Rx = RecordBtn },
  };
  static readonly Dictionary<string, Hit> known = new Dictionary<string, Hit>();
  public static DateTime ScannedAt = DateTime.MinValue;
  static readonly string[] PopupCls = { "ZPReactionWndClass", "ZGridMultiLevelPopupWndClass", "WCN_ModelessWnd", "zLeaveWndClass" };

  public static void Scan() {
    known.Clear();
    var sw = Stopwatch.StartNew();
    foreach (var w in Wins()) {
      if (PopupCls.Contains(w.Cls)) continue;
      foreach (var h in Walk(w, sw, 4000)) {
        if (h.Name.Length == 0) continue;
        bool btn = h.Type == ControlType.Button || h.Type == ControlType.SplitButton, menu = h.Type == ControlType.MenuItem;
        if (!btn && !menu) continue;
        foreach (var r in Roles) if (!known.ContainsKey(r.Key) && (r.Menu ? menu : btn) && r.Rx.IsMatch(h.Name)) { known[r.Key] = h; break; }
      }
    }
    ScannedAt = DateTime.Now;
  }
  // Szybki skan samego górnego paska okna spotkania (tam pojawia się wskaźnik nagrywania) — ~300 ms zamiast ~1,2 s.
  public static void ScanTop() {
    Hit vm; if (!known.TryGetValue("view", out vm)) return;
    AutomationElement top = null;
    try { var p = RW.GetParent(vm.El); if (p != null) top = RW.GetParent(p); } catch {}
    if (top == null) return;
    Hit ind = null;
    foreach (var h in All(top, vm.W)) if (h.Type == ControlType.Button && RecIndicator.IsMatch(h.Name)) { ind = h; break; }
    if (ind != null) known["recind"] = ind; else known.Remove("recind");
  }
  public static bool FloatToolbar() {
    var ps = Pids(); bool found = false;
    if (ps.Count == 0) return false;
    N.EnumWindows((h, l) => {
      uint p; N.GetWindowThreadProcessId(h, out p);
      if (ps.Contains((int)p) && N.IsWindowVisible(h) && N.Cls(h) == "ZPFloatToolbarClass") { found = true; return false; }
      return true;
    }, IntPtr.Zero);
    return found;
  }
  public static void Fresh(int maxAgeMs) { if ((DateTime.Now - ScannedAt).TotalMilliseconds > maxAgeMs) Scan(); }
  // Zwraca przycisk danej roli z aktualną nazwą; gdy zniknął lub zmienił rolę — opcjonalnie skanuje ponownie.
  public static Hit Get(string key, bool rescan = true) {
    var role = Roles.First(r => r.Key == key); Hit h;
    if (known.TryGetValue(key, out h)) {
      try { var n = h.El.Current.Name ?? ""; if (role.Rx.IsMatch(n)) { h.Name = n; return h; } } catch {}
      known.Remove(key);
    }
    if (!rescan || (DateTime.Now - ScannedAt).TotalMilliseconds < 400) return null;
    Scan(); known.TryGetValue(key, out h); return h;
  }
  public static Hit WaitFor(Func<Hit, bool> pred, Func<Win, bool> wf, int ms, bool share = false) {
    var sw = Stopwatch.StartNew();
    while (sw.ElapsedMilliseconds < ms) {
      var h = Find(pred, wf, 1200, share); if (h != null) return h;
      Thread.Sleep(80);
    }
    return null;
  }
  public static Win WaitWin(string cls, int ms, bool share = false) {
    var sw = Stopwatch.StartNew();
    while (sw.ElapsedMilliseconds < ms) { var w = Wins(share).FirstOrDefault(x => x.Cls == cls); if (w != null) return w; Thread.Sleep(60); }
    return null;
  }

  static readonly string LogPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "helper.log");
  public static void Log(string s) {
    try {
      var fi = new System.IO.FileInfo(LogPath); if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();
      System.IO.File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + s + "\r\n", Encoding.UTF8);
    } catch {}
  }
  public static void ActivateMeeting() {
    var m = Meeting(); if (m == IntPtr.Zero) return;
    if (IsZoom(N.GetForegroundWindow())) return;
    N.SwitchToThisWindow(m, true);
    var sw = Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < 400 && !IsZoom(N.GetForegroundWindow())) Thread.Sleep(20);
    Thread.Sleep(50);
  }
  public static void Click(Hit h) {
    try { ClickInner(h); }
    catch (InvalidOperationException) {
      // Niektóre elementy Zooma (menu) odrzucają Invoke — wtedy krótkie kliknięcie myszą.
      RealClick(h);
    }
  }
  static void ClickInner(Hit h) {
    object o; var e = h.El;
    if (e.TryGetCurrentPattern(InvokePattern.Pattern, out o)) { ((InvokePattern)o).Invoke(); return; }
    if (e.TryGetCurrentPattern(TogglePattern.Pattern, out o)) { ((TogglePattern)o).Toggle(); return; }
    if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out o)) { ((SelectionItemPattern)o).Select(); return; }
    if (e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out o)) { ((ExpandCollapsePattern)o).Expand(); return; }
    RealClick(h);
  }
  // Ostateczność dla elementów bez wzorców UIA (np. kafelki menu "Więcej"): krótkie kliknięcie myszą i powrót kursora.
  public static void RealClick(Hit h) {
    var r = h.El.Current.BoundingRectangle;
    if (r.IsEmpty || double.IsInfinity(r.X)) throw new Exception("element bez położenia: " + h.Name);
    Log("realclick " + h.Name + " @ " + r);
    N.PT old; N.GetCursorPos(out old);
    N.SetCursorPos((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2)); Thread.Sleep(40);
    N.mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(30); N.mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
    Thread.Sleep(30); N.SetCursorPos(old.X, old.Y);
  }
}

// Pamięta aktywne okno i pozycję okna spotkania; po akcji oddaje fokus, jeśli zabrał go Zoom.
class FocusGuard : IDisposable {
  readonly IntPtr prev, meet, above; readonly bool prevZoom; public bool Keep; public int WatchMs = 700; readonly Action before;
  public FocusGuard(Action beforeRestore = null) {
    before = beforeRestore;
    prev = N.GetForegroundWindow(); prevZoom = prev != IntPtr.Zero && Z.IsZoom(prev);
    meet = Z.Meeting(); above = meet != IntPtr.Zero ? N.GetWindow(meet, 3 /*GW_HWNDPREV*/) : IntPtr.Zero;
  }
  public void Dispose() {
    if (before != null) before();
    if (Keep || prevZoom || prev == IntPtr.Zero) return;
    // Zoom potrafi aktywować okno z opóźnieniem (np. po zamknięciu wyskakującego panelu), więc pilnujemy przez ~700 ms.
    var sw = Stopwatch.StartNew(); int calm = 0;
    while (sw.ElapsedMilliseconds < WatchMs) {
      var fg = N.GetForegroundWindow();
      if (fg != prev && (fg == IntPtr.Zero || Z.IsZoom(fg))) {
        if (meet != IntPtr.Zero && above != IntPtr.Zero) N.SetWindowPos(meet, above, 0, 0, 0, 0, 0x0013 /*NOSIZE|NOMOVE|NOACTIVATE*/);
        N.Activate(prev, fg); calm = 0;
        var now = N.GetForegroundWindow();
        if (now != prev) Z.Log("focus: nie udało się przywrócić " + N.Cls(prev) + ", aktywne: " + N.Cls(now));
      } else if (fg == prev && ++calm >= 8 && sw.ElapsedMilliseconds > WatchMs / 2) break;
      Thread.Sleep(25);
    }
  }
}

static class Actions {
  static bool Toolbar(Win w) { return w.Cls != "ZPReactionWndClass"; }

  public static string State(bool fullScan) {
    // full=true wymusza pełny skan; zwykle czytamy tylko nazwy zapamiętanych przycisków.
    if (Z.Pids().Count > 0) Z.Fresh(fullScan ? 0 : 6000);
    return BuildState();
  }

  // --- Obserwacja stanu (tryb "watch"): co ~300 ms tani odczyt, zmiany wysyłane od razu ---
  static string lastSig = "", lastState = ""; static bool pendingScan;
  static DateTime topScanAt = DateTime.MinValue, missScanAt = DateTime.MinValue, recBoostUntil = DateTime.MinValue;
  public static string WatchTick() {
    if (Z.Pids().Count == 0) { lastSig = ""; return BuildState(); }
    // Zmiana układu okien (start/koniec spotkania, start/koniec udostępniania) => pełny skan od razu.
    var m = Z.Meeting();
    var sig = (m != IntPtr.Zero) + "|" + (m != IntPtr.Zero && N.IsWindowVisible(m)) + "|" + Z.FloatToolbar();
    var now = DateTime.Now;
    // Najpierw wysyłamy stan (udostępnianie znamy z okien od razu), pełny skan w następnym cyklu.
    if (sig != lastSig) { lastSig = sig; pendingScan = true; return BuildState(); }
    if (pendingScan || (now - Z.ScannedAt).TotalSeconds > 20) { pendingScan = false; Z.Scan(); topScanAt = now; }
    else if (now < recBoostUntil || (now - topScanAt).TotalMilliseconds > 2500) { Z.ScanTop(); topScanAt = now; }
    return BuildState();
  }
  // Zwraca stan tylko gdy się zmienił (bez pola ms), inaczej null.
  public static string WatchChanged() { return IfChanged(WatchTick()); }
  static string IfChanged(string s) {
    var key = Regex.Replace(s, ",\"ms\":\\d+", "");
    if (key == lastState) return null;
    lastState = key; return s;
  }

  static string BuildState() {
    var sw = Stopwatch.StartNew();
    string audio = null, video = null, view = null; bool? hand = null; bool sharing = false, recording = false;
    var m = Z.Meeting();
    bool meeting = m != IntPtr.Zero;
    if (Z.Pids().Count > 0) {
      var a = Z.Get("audio", false);
      // Zgubiony przycisk mikrofonu podczas spotkania (np. zmiana paska) => skan, ale nie częściej niż co 3 s.
      if (a == null && meeting && (DateTime.Now - missScanAt).TotalSeconds > 3) { missScanAt = DateTime.Now; Z.Scan(); a = Z.Get("audio", false); }
      if (a != null) { audio = Z.NoAudio.IsMatch(a.Name) ? "none" : Z.IsMuted.IsMatch(a.Name) ? "muted" : "unmuted"; meeting = true; }
      var v = Z.Get("video", false); if (v != null) video = Z.VideoOff.IsMatch(v.Name) ? "off" : "on";
      var hh = Z.Get("hand", false); if (hh != null) hand = Z.HandUp.IsMatch(hh.Name);
      // Udostępnianie = widoczny pływający pasek Zooma (sprawdzane przez Win32, natychmiast).
      if (Z.FloatToolbar() || Z.Get("stopshare", false) != null) { sharing = true; meeting = true; }
      if (Z.Get("recind", false) != null) recording = true;
      var vm = Z.Get("view", false);
      if (vm != null) {
        var n = vm.Name; var i = n.IndexOf(','); var vv = i >= 0 ? n.Substring(i + 1).Trim().ToLowerInvariant() : "";
        view = Regex.IsMatch(vv, "mówc|speaker") ? "speaker" : Regex.IsMatch(vv, "galer|gallery") ? "gallery" : vv;
      }
    }
    bool full = false;
    if (m != IntPtr.Zero && N.IsWindowVisible(m)) {
      N.RECT r; N.GetWindowRect(m, out r);
      var mi = new N.MONITORINFO { cbSize = Marshal.SizeOf(typeof(N.MONITORINFO)) };
      if (N.GetMonitorInfo(N.MonitorFromWindow(m, 2), ref mi))
        full = r.L <= mi.rcMonitor.L && r.T <= mi.rcMonitor.T && r.R >= mi.rcMonitor.R && r.B >= mi.rcMonitor.B;
    }
    return "{\"ok\":true,\"meeting\":" + B(meeting || m != IntPtr.Zero) + ",\"audio\":" + S(audio) + ",\"video\":" + S(video) +
      ",\"hand\":" + (hand.HasValue ? B(hand.Value) : "null") + ",\"sharing\":" + B(sharing) + ",\"recording\":" + B(recording) +
      ",\"view\":" + S(view) + ",\"fullscreen\":" + B(full) + ",\"ms\":" + sw.ElapsedMilliseconds + "}";
  }

  public static string Do(string action, string arg) {
    if (action == "show") return Show();
    if (action == "start") return Start();
    if (Z.Pids().Count == 0) return Err("Zoom nie jest uruchomiony");
    try { return DoInner(action, arg); }
    // Po nagrywaniu sprawdź górny pasek od razu (wskaźnik); udostępnianie wykrywa zmiana okien, resztę — odczyt nazw.
    finally { if (action == "record_toggle") recBoostUntil = DateTime.Now.AddSeconds(6); }
  }
  // Stan wysyłamy zaraz po kliknięciu — przed pilnowaniem fokusu, które trwa do ~0,7 s.
  static void PushNow() {
    try { Thread.Sleep(80); var s = IfChanged(BuildState()); if (s != null) Program.Reply("0", s); } catch {}
  }
  static string DoInner(string action, string arg) {
    using (var g = new FocusGuard(PushNow)) {
      switch (action) {
        case "mute_toggle": return Press("audio", "mikrofon");
        case "mute": return Cond("audio", "mikrofon", n => Z.Mute.IsMatch(n) && !Z.IsMuted.IsMatch(n));
        case "unmute": return Cond("audio", "mikrofon", n => Z.IsMuted.IsMatch(n) || Z.NoAudio.IsMatch(n));
        case "video_toggle": return Press("video", "kamera");
        case "video_on": return Cond("video", "kamera", n => Z.VideoOff.IsMatch(n));
        case "video_off": return Cond("video", "kamera", n => !Z.VideoOff.IsMatch(n));
        case "hand_toggle": return Press("hand", "ręka");
        case "participants": return Press("participants", "uczestnicy");
        case "chat": return Press("chat", "czat");
        case "react": return React(arg);
        case "leave": return LeaveDlg(Z.LeaveBtn);
        case "end_all": return LeaveDlg(Z.EndAllBtn);
        case "mute_all": return MuteAll();
        case "record_toggle": return Record();
        case "fullscreen": return ViewItem(Z.FullScreen, true);
        case "view_speaker": return ViewItem(Z.Speaker, false);
        case "view_gallery": return ViewItem(Z.Gallery, false);
        case "view_toggle": {
          var vm = Z.Get("view");
          bool speaker = vm != null && Regex.IsMatch(vm.Name, "mówc|speaker", RegexOptions.IgnoreCase);
          return ViewItem(speaker ? Z.Gallery : Z.Speaker, false);
        }
        case "share_toggle": return ShareToggle(arg, g);
        case "click": {
          if (string.IsNullOrEmpty(arg)) return Err("brak wzorca");
          var rx = new Regex(arg, RegexOptions.IgnoreCase);
          var h = Z.Find(x => x.Name.Length > 0 && rx.IsMatch(x.Name), null, 2500);
          if (h == null) return Err("nie znaleziono: " + arg);
          Z.Click(h); return Ok(h.Name);
        }
        default: return Err("nieznana akcja " + action);
      }
    }
  }

  static string Press(string role, string what) {
    var h = Z.Get(role); if (h == null) return Err("nie znaleziono przycisku: " + what + " (czy trwa spotkanie?)");
    Z.Click(h); return Ok(h.Name);
  }
  static string Cond(string role, string what, Func<string, bool> needed) {
    var h = Z.Get(role); if (h == null) return Err("nie znaleziono przycisku: " + what);
    if (!needed(h.Name)) return Ok("bez zmian");
    Z.Click(h); return Ok(h.Name);
  }
  // "Nowe spotkanie" w głównym oknie Zoom. Gdy Zoom nie działa — uruchamia go i czeka na główne okno.
  static readonly Regex NewMeetingBtn = new Regex(@"^(Nowe spotkanie|Nowe spotk|Rozpocznij spotkanie|New meeting|Start meeting)", RegexOptions.IgnoreCase);
  static string Start() {
    if (Z.Meeting() != IntPtr.Zero) return Ok("spotkanie już trwa");
    var sw = Stopwatch.StartNew();
    if (Z.Pids().Count == 0) {
      var r = Show(); if (r.Contains("\"ok\":false")) return r;
    }
    IntPtr m = IntPtr.Zero;
    while (sw.ElapsedMilliseconds < 12000 && (m = Z.MainWindow()) == IntPtr.Zero) Thread.Sleep(300);
    if (m == IntPtr.Zero) return Err("nie znaleziono głównego okna Zoom");
    if (N.IsIconic(m)) N.ShowWindow(m, 9 /*SW_RESTORE*/);
    else if (!N.IsWindowVisible(m)) N.ShowWindow(m, 5 /*SW_SHOW*/);
    var w = new Win { H = m, Cls = "ZPPTMainFrmWndClassEx" };
    List<Hit> all = null; Hit btn = null;
    while (sw.ElapsedMilliseconds < 13000) {
      all = Z.All(AutomationElement.FromHandle(m), w);
      btn = all.FirstOrDefault(h => (h.Type == ControlType.Button || h.Type == ControlType.SplitButton || h.Type == ControlType.ListItem) && NewMeetingBtn.IsMatch(h.Name));
      if (btn != null) break;
      Thread.Sleep(300);
    }
    if (btn == null) {
      Z.Log("start: brak przycisku Nowe spotkanie; przyciski: " + string.Join(" | ", (all ?? new List<Hit>()).Where(h => h.Name.Length > 0 && h.Type != ControlType.Pane).Select(h => h.Name).Distinct().Take(60)));
      return Err("nie znaleziono przycisku „Nowe spotkanie”");
    }
    Z.Click(btn);
    Z.Log("start: " + btn.Name);
    return Ok(btn.Name);
  }
  // Okno spotkania, a bez spotkania główne okno Zoom (także z zasobnika); gdy Zoom nie działa — uruchamia go.
  static string Show() {
    if (Z.Pids().Count == 0) {
      var exe = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Zoom\bin\Zoom.exe");
      if (!System.IO.File.Exists(exe)) exe = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Zoom\bin\Zoom.exe");
      if (!System.IO.File.Exists(exe)) return Err("nie znaleziono Zoom.exe");
      Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
      return Ok("uruchamiam Zoom");
    }
    var m = Z.Meeting(); string what = "okno spotkania";
    if (m == IntPtr.Zero) { m = Z.MainWindow(); what = "okno Zoom"; }
    if (m == IntPtr.Zero) return Err("nie znaleziono okna Zoom");
    if (N.IsIconic(m)) N.ShowWindow(m, 9 /*SW_RESTORE*/);
    else if (!N.IsWindowVisible(m)) N.ShowWindow(m, 5 /*SW_SHOW*/);
    N.Activate(m, N.GetForegroundWindow());
    return N.GetForegroundWindow() == m ? Ok("pokazano " + what) : Err("Windows nie pozwolił wysunąć okna");
  }
  static string React(string arg) {
    int n; if (!int.TryParse(arg, out n) || n < 4 || n > 9) n = 5; // 4 klaskanie, 5 kciuk, 6 serce, 7 radość, 8 wow, 9 tada
    var rx = new Regex(@"Alt\+Shift\+" + n + @"\b");
    var pop = Z.Wins().FirstOrDefault(w => w.Cls == "ZPReactionWndClass");
    if (pop == null) {
      var b = Z.Get("react"); if (b == null) return Err("nie znaleziono przycisku reakcji");
      Z.Click(b); pop = Z.WaitWin("ZPReactionWndClass", 1500);
      if (pop == null) return Err("panel reakcji się nie otworzył");
    }
    var r = Z.WaitFor(h => h.Type == ControlType.Button && rx.IsMatch(h.Name), w => w.Cls == "ZPReactionWndClass", 1500);
    if (r == null) return Err("nie znaleziono reakcji " + n);
    Z.Click(r); Thread.Sleep(150);
    var still = Z.Wins().FirstOrDefault(w => w.Cls == "ZPReactionWndClass"); if (still != null) N.Esc(still.H);
    return Ok(r.Name);
  }
  static string LeaveDlg(Regex which) {
    var b = Z.Get("leave"); if (b == null) return Err("nie znaleziono przycisku Koniec");
    Z.Click(b);
    var t = Z.WaitFor(h => h.Type == ControlType.Button && which.IsMatch(h.Name.Trim()), w => w.Cls != "ConfMultiTabContentWndClass", 2000);
    if (t == null) return Err("brak opcji w oknie zakończenia (może nie jesteś prowadzącym?)");
    Z.Click(t); return Ok(t.Name);
  }
  static string MuteAll() {
    bool opened = false;
    var b = Z.Btn(Z.MuteAllBtn);
    if (b == null) {
      var p = Z.Get("participants"); if (p == null) return Err("nie znaleziono przycisku Uczestnicy");
      Z.Click(p); opened = true;
      b = Z.WaitFor(h => h.Type == ControlType.Button && Z.MuteAllBtn.IsMatch(h.Name), null, 2000);
      if (b == null) return Err("brak 'Wycisz wszystkich' (tylko prowadzący/współprowadzący)");
    }
    Z.Click(b);
    var yes = Z.WaitFor(h => h.Type == ControlType.Button && Z.YesBtn.IsMatch(h.Name.Trim()), w => w.Cls != "ConfMultiTabContentWndClass", 1500);
    if (yes != null) Z.Click(yes);
    if (opened) { Thread.Sleep(200); var p = Z.Get("participants"); if (p != null) Z.Click(p); }
    return Ok("wyciszono wszystkich");
  }
  static string Record() {
    // Trwa nagrywanie -> wskaźnik w górnym pasku otwiera okienko z "Zatrzymaj nagrywanie".
    Z.Fresh(1500); var ind = Z.Get("recind", false);
    if (ind != null) {
      Z.Click(ind);
      var pop = Z.WaitWin("RecordInProgressMenu", 1500);
      var stop = Z.WaitFor(h => h.Type == ControlType.Button && Z.StopRec.IsMatch(h.Name), w => w.Cls == "RecordInProgressMenu" || w.Cls != "ConfMultiTabContentWndClass", 1500);
      if (stop == null) { if (pop != null) N.Esc(pop.H); return Err("nie znaleziono 'Zatrzymaj nagrywanie'"); }
      Z.Click(stop); return Ok(stop.Name);
    }
    var rec = Z.Get("record", false);
    if (rec == null) {
      var more = Z.Get("more"); if (more == null) return Err("nie znaleziono 'Nagrywaj' ani menu 'Więcej'");
      Z.Click(more);
      rec = Z.WaitFor(h => Z.RecordBtn.IsMatch(h.Name), w => w.Cls == "ZGridMultiLevelPopupWndClass", 1500);
      if (rec == null) return Err("brak 'Nagrywaj' w menu Więcej");
      Z.Click(rec); // kafelki menu nie mają wzorca Invoke -> krótkie kliknięcie myszą
    } else Z.Click(rec);
    var here = Z.WaitFor(h => Z.RecordHere.IsMatch(h.Name), w => w.Cls != "ConfMultiTabContentWndClass", 700);
    if (here != null) Z.Click(here);
    var grid = Z.Wins().FirstOrDefault(w => w.Cls == "ZGridMultiLevelPopupWndClass"); if (grid != null) N.Esc(grid.H);
    return Ok("nagrywanie");
  }
  static string ViewItem(Regex item, bool lastAsFallback) {
    var vm = Z.Get("view"); if (vm == null) return Err("nie znaleziono menu Widok");
    // Menu Widok odmawia Invoke, gdy okno spotkania nie jest aktywne — aktywujemy je na chwilę (FocusGuard przywróci fokus).
    Z.ActivateMeeting();
    Z.Click(vm);
    // Zoom ma kilka okien WCN_ModelessWnd (np. podpowiedzi) — szukamy tego z pozycjami menu.
    // Pozycje tego menu odrzucają UIA Invoke, ale przyjmują MSAA accDoDefaultAction.
    var sw = Stopwatch.StartNew(); string lastErr = "menu Widok się nie otworzyło"; IntPtr pop = IntPtr.Zero;
    try {
      while (sw.ElapsedMilliseconds < 2500) {
        Thread.Sleep(100);
        foreach (var w in Z.Wins().Where(x => x.Cls == "WCN_ModelessWnd")) {
          var items = Msaa.Items(w.H);
          if (items.Count < 3) continue;
          pop = w.H;
          var t = items.FirstOrDefault(i => item.IsMatch(i.Name));
          if (t == null && lastAsFallback) t = items.Last();
          if (t == null) { lastErr = "brak pozycji w menu Widok"; Z.Log("menu: " + string.Join(" | ", items.Select(i => i.Name))); break; }
          t.Do(); return Ok(t.Name);
        }
      }
      return Err(lastErr);
    } finally {
      Thread.Sleep(150);
      if (pop != IntPtr.Zero && N.IsWindowVisible(pop)) N.Esc(pop);
    }
  }
  static string ShareToggle(string arg, FocusGuard g) {
    // Na pływającym pasku udostępniania Invoke nic nie robi — tylko prawdziwe kliknięcie kończy udostępnianie.
    Z.Fresh(1500); var stop = Z.Get("stopshare", false);
    if (stop != null) { g.WatchMs = 2500; Z.RealClick(stop); return Ok(stop.Name); } // Zoom aktywuje okno spotkania ~1 s po zakończeniu
    var b = Z.Get("share"); if (b == null) return Err("nie znaleziono przycisku Udostępnij");
    Z.Click(b);
    var dlg = Z.WaitWin("ZPShareEntranceClass", 3000, true); if (dlg == null) return Err("okno udostępniania się nie otworzyło");
    int screen; int.TryParse(arg, out screen);
    if (screen <= 0) { g.Keep = true; N.SwitchToThisWindow(dlg.H, true); return Ok("wybierz, co udostępnić"); }
    // Pierwsza lista w oknie to ekrany; wybieramy n-ty i zatwierdzamy.
    // Całe okno udostępniania potrafi zawiesić UIA (miniatury, pliki), więc pytamy tylko o pierwszą listę.
    var items = new List<Hit>(); var sw = Stopwatch.StartNew();
    var root = Z.Root(dlg);
    while (items.Count == 0 && sw.ElapsedMilliseconds < 2500) {
      var list = Z.First(root, dlg, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.List));
      if (list != null) items = Z.All(list.El, dlg, TreeScope.Children).Where(h => h.Type == ControlType.ListItem).ToList();
      if (items.Count == 0) Thread.Sleep(100);
    }
    if (items.Count == 0) { g.Keep = true; N.SwitchToThisWindow(dlg.H, true); return Err("nie znaleziono listy ekranów"); }
    var it = items[Math.Min(screen, items.Count) - 1];
    Z.Click(it); Thread.Sleep(200);
    // Szukanie przycisku "Udostępnij" w tym oknie zawiesza UIA — Enter zatwierdza zaznaczony ekran.
    N.PostMessage(dlg.H, 0x0100, (IntPtr)0x0D, (IntPtr)0x001C0001); N.PostMessage(dlg.H, 0x0101, (IntPtr)0x0D, unchecked((IntPtr)(int)0xC01C0001));
    var sw2 = Stopwatch.StartNew(); while (sw2.ElapsedMilliseconds < 2000 && N.IsWindowVisible(dlg.H)) Thread.Sleep(50);
    if (N.IsWindowVisible(dlg.H)) { g.Keep = true; N.SwitchToThisWindow(dlg.H, true); return Err("nie udało się zatwierdzić — wybierz ręcznie"); }
    return Ok("udostępniono: " + it.Name);
  }

  public static string Dump(string clsRx) {
    var sb = new StringBuilder(); var rx = string.IsNullOrEmpty(clsRx) ? null : new Regex(clsRx);
    var sw = Stopwatch.StartNew();
    foreach (var w in Z.Wins(true)) {
      if (rx != null && !rx.IsMatch(w.Cls)) continue;
      sb.Append("#### ").Append(w.Cls).Append('\n');
      foreach (var h in Z.Walk(w, sw, 6000)) {
        if (h.Name.Length == 0 || h.Type == ControlType.Pane) continue;
        sb.Append(h.Type.ProgrammaticName.Replace("ControlType.", "")).Append(" | ").Append(h.Name.Length > 100 ? h.Name.Substring(0, 100) : h.Name).Append('\n');
      }
    }
    return "{\"ok\":true,\"dump\":" + S(sb.ToString()) + "}";
  }

  public static string Ok(string msg) { return "{\"ok\":true,\"msg\":" + S(msg) + "}"; }
  public static string Err(string msg) { return "{\"ok\":false,\"err\":" + S(msg) + "}"; }
  static string B(bool b) { return b ? "true" : "false"; }
  public static string S(string s) {
    if (s == null) return "null";
    var sb = new StringBuilder("\"");
    foreach (var c in s) {
      if (c == '"' || c == '\\') sb.Append('\\').Append(c);
      else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
      else sb.Append(c);
    }
    return sb.Append('"').ToString();
  }
}

static class Program {
  static readonly object outLock = new object();
  public static void Reply(string id, string json) { lock (outLock) { Console.Out.Write(id + " " + json + "\n"); Console.Out.Flush(); } }

  [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  static void Main(string[] args) {
    // Współrzędne z UIA są fizyczne; bez tego kliknięcia myszą trafiałyby obok na ekranach ze skalowaniem.
    try { if (!SetProcessDpiAwarenessContext((IntPtr)(-4))) SetProcessDPIAware(); } catch { try { SetProcessDPIAware(); } catch {} }
    Console.InputEncoding = new UTF8Encoding(false);
    Console.OutputEncoding = new UTF8Encoding(false);
    if (args.Length > 0) {
      string res = null;
      var th = new Thread(() => { try { res = Run(args[0], args.Length > 1 ? args[1] : "", args.Length > 2 ? args[2] : ""); } catch (Exception e) { res = Actions.Err(e.Message); } });
      th.IsBackground = true; th.Start();
      Console.WriteLine(th.Join(20000) ? res : Actions.Err("przekroczono czas"));
      return;
    }
    string line;
    while ((line = Console.In.ReadLine()) != null) {
      var parts = line.Split(new[] { ' ' }, 4);
      if (parts.Length < 2) continue;
      string id = parts[0], cmd = parts[1], a1 = parts.Length > 2 ? parts[2] : "", a2 = parts.Length > 3 ? parts[3] : "";
      string result = null;
      var t = new Thread(() => { try { result = Run(cmd, a1, a2); } catch (Exception e) { result = Actions.Err(e.GetType().Name + ": " + e.Message); } });
      t.IsBackground = true; t.Start();
      if (!t.Join(cmd == "dump" ? 20000 : 8000)) result = Actions.Err("przekroczono czas");
      Reply(id, result);
    }
  }
  static readonly object sync = new object();
  static Thread watcher;
  // Wątek obserwujący: co ~300 ms tani odczyt stanu, zmiany wysyłane jako linia "0 {stan}".
  static void StartWatch() {
    if (watcher != null) return;
    watcher = new Thread(() => {
      while (true) {
        string s = null;
        if (Monitor.TryEnter(sync, 0)) {
          try { s = Actions.WatchChanged(); } catch (Exception e) { Z.Log("watch: " + e.Message); }
          finally { Monitor.Exit(sync); }
        }
        if (s != null) Reply("0", s);
        Thread.Sleep(300);
      }
    });
    watcher.IsBackground = true; watcher.Start();
  }
  static string Run(string cmd, string a1, string a2) {
    // Wątek, który przekroczył czas, może jeszcze działać — pamięć przycisków chroni blokada.
    if (!Monitor.TryEnter(sync, 10000)) return Actions.Err("zajęty");
    try { return RunLocked(cmd, a1, a2); }
    catch (Exception e) {
      var st = (e.StackTrace ?? "").Split('\n').FirstOrDefault(l => l.Contains("Actions.") || l.Contains("Z.")) ?? "";
      return Actions.Err(e.GetType().Name + ": " + e.Message + " @ " + st.Trim());
    }
    finally { Monitor.Exit(sync); }
  }
  static string RunLocked(string cmd, string a1, string a2) {
    switch (cmd) {
      case "ping": return Actions.Ok("pong");
      case "state": return Actions.State(a1 == "full");
      case "watch": StartWatch(); return Actions.Ok("watch");
      case "do": return Actions.Do(a1, a2);
      case "dump": return Actions.Dump(a1);
      default: return Actions.Err("nieznane polecenie");
    }
  }
}
