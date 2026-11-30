# Zoom (bez skrótów) — wtyczka Ulanzi Studio

Steruje spotkaniem Zoom przez **Windows UI Automation** zamiast skrótów klawiszowych,
więc okno Zoom nie musi być aktywne. Ikony przycisków pokazują stan (wyciszony, kamera, udostępnianie, ręka, nagrywanie, widok).

## Wymagane ustawienie Zoom
Ustawienia → **Spotkania i webinary** → zaznacz **„Sterowniki spotkania powinny być widoczne”**
(ang. *Always show meeting controls*). Bez tego pasek narzędzi się chowa i przyciski znikają z UI Automation.

## Jak to działa
- `plugin/app.js` — wtyczka Node (protokół Ulanzi przez WebSocket). Po naciśnięciu od razu zmienia ikonę,
  a helper w trybie `watch` sam wysyła zmiany stanu (co ~0,3 s: nazwy zapamiętanych przycisków; udostępnianie
  po pływającym pasku Zooma; nagrywanie po wskaźniku w górnym pasku, sprawdzanym co ~2,5 s).
- Nagrywanie: gdy trwa, przycisk otwiera okienko nagrywania Zooma i klika „Zatrzymaj nagrywanie”.
- `helper/ZoomBridge.exe` (źródło `ZoomBridge.cs`) — znajduje przyciski Zooma po nazwach dostępności
  (skróty w nazwach, np. `Alt+A`, `Alt+V`, `Alt+S`, są niezależne od języka) i je „klika” przez UIA/MSAA.
- Przycisk „Opuść spotkanie” poza spotkaniem zmienia się w „Rozpocznij spotkanie Zoom” (akcja `start` klika „Nowe spotkanie” w głównym oknie Zooma; gdy Zoom nie działa, najpierw go uruchamia).
- Zoom przy takim kliknięciu zabiera fokus — helper od razu oddaje go oknu, w którym pracowałeś.
- Kilka elementów Zooma nie przyjmuje kliknięć UIA; wtedy helper robi krótkie kliknięcie myszą i przywraca kursor:
  przycisk „Zatrzymaj udostępnianie” oraz „Nagrywaj” w menu „Więcej” (jeśli przypniesz „Nagrywaj” do paska Zoom, mysz nie jest potrzebna).

## Przebudowa
```
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /optimize /out:helper\ZoomBridge.exe ^
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll ^
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll ^
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll ^
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\Accessibility.dll helper\ZoomBridge.cs
powershell -ExecutionPolicy Bypass -File tools\build-icons.ps1
```
`build-icons.ps1` rysuje ikonę „Rozpocznij spotkanie Zoom” z ikoną aplikacji wziętą z zainstalowanego `Zoom.exe`
(w repozytorium jest neutralna ikona z kamerą).
Test helpera ręcznie: `helper\ZoomBridge.exe state` albo `helper\ZoomBridge.exe do mute_toggle`.
Akcje: `mute_toggle mute unmute video_toggle video_on video_off share_toggle [nr ekranu] leave end_all hand_toggle
react 4..9 mute_all record_toggle start participants chat fullscreen view_toggle view_gallery view_speaker show click <regex>`,
diagnostyka: `dump [regex klasy okna]`. Logi: `plugin.log`, `helper.log`.
