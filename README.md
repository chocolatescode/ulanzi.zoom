# Zoom (bez skrótów) – wtyczka do Ulanzi Studio

Przyciski na Ulanzi Deck do sterowania spotkaniem Zoom: mikrofon, kamera, udostępnianie ekranu, ręka, reakcje,
nagrywanie, widok i wyjście ze spotkania. Ikony na bieżąco pokazują stan: czerwony mikrofon, gdy jesteś wyciszona,
zielone udostępnianie, gdy udostępniasz ekran itd.

Wtyczka **nie używa skrótów klawiszowych**. Naciska przyciski Zooma przez Windows UI Automation, więc działa także wtedy,
gdy okno spotkania jest w tle, a Ty piszesz w innym programie. Po kliknięciu od razu oddaje fokus oknu, w którym pracowałaś.

## Przyciski

| Przycisk | Co robi |
|---|---|
| **Mikrofon** | wycisza / włącza mikrofon (do wyboru: przełącz, tylko wycisz, tylko włącz) |
| **Kamera** | włącza / wyłącza wideo |
| **Udostępnij ekran** | zaczyna udostępnianie wybranego ekranu albo je kończy |
| **Opuść / rozpocznij spotkanie** | na spotkaniu: opuszcza je albo kończy dla wszystkich; poza spotkaniem: **„Rozpocznij spotkanie Zoom”** (nowe spotkanie) |
| **Podnieś rękę** | podnosi / opuszcza rękę |
| **Reakcja** | brawa, kciuk, serce, śmiech, wow, hura |
| **Wycisz wszystkich** | dla prowadzącego i współprowadzącego |
| **Nagrywanie** | zaczyna / kończy nagrywanie |
| **Uczestnicy**, **Czat** | otwierają / zamykają panel |
| **Pełny ekran** | przełącza pełny ekran okna spotkania |
| **Widok galeria / mówca** | przełącza widok; ikona pokazuje bieżący |
| **Pokaż okno Zoom** | wysuwa okno spotkania (albo główne okno Zooma) na wierzch |
| **Własny przycisk Zoom** | klika dowolny element Zooma, którego nazwa pasuje do wzorca |

Poza spotkaniem ikony są wyszarzone.

## Instalacja

1. Pobierz `com.ulanzi.zoomctl.ulanziPlugin.zip` z zakładki **[Releases](../../releases/latest)**.
   Możesz też pobrać całe repozytorium przyciskiem **Code → Download ZIP**.
2. Naciśnij **Win+R**, wpisz `%APPDATA%\Ulanzi\UlanziDeck\Plugins` i naciśnij Enter.
3. Wypakuj tam archiwum. W środku ma być od razu folder `com.ulanzi.zoomctl.ulanziPlugin`, a nie folder w folderze.
4. Zamknij Ulanzi Studio (prawy przycisk na ikonie przy zegarze Windows → wyjście) i uruchom je ponownie.
5. Na liście akcji znajdziesz kategorię **Zoom (UIA)**. Przeciągnij przyciski na deck.

Wtyczka jest gotowa do użycia: biblioteka `ws` i program pomocniczy `ZoomBridge.exe` są dołączone.

### Wymagane ustawienie w Zoomie

W Zoomie wejdź w **Ustawienia → Spotkania i webinary** i zaznacz
**„Sterowniki spotkania powinny być widoczne”** (ang. *Always show meeting controls*).
Bez tego Zoom chowa pasek z przyciskami i wtyczka nie ma czego nacisnąć.

### Ikona „Rozpocznij spotkanie” z logo Zooma (opcjonalnie)

W paczce jest neutralna zielona ikona z kamerą. Jeśli wolisz ikonę aplikacji Zoom, uruchom w folderze wtyczki:

```
powershell -ExecutionPolicy Bypass -File tools\build-icons.ps1
```

Skrypt przerysuje ikony i do „Rozpocznij spotkanie Zoom” weźmie ikonę z Twojego zainstalowanego `Zoom.exe`.
Potem uruchom Ulanzi Studio ponownie.

## Aktualizacja

Zamknij Ulanzi Studio, wypakuj nową wersję w to samo miejsce z nadpisaniem plików i uruchom Studio ponownie.
Ustawienia przycisków zostają.

## Wymagania

- Windows 10 lub 11 (z .NET Framework 4, który jest w systemie)
- Ulanzi Studio 2.1 lub nowsze
- Zoom Workplace dla Windows, w języku polskim lub angielskim

## Rozwiązywanie problemów

Wtyczka zapisuje dzienniki w swoim folderze: `plugin.log` (każde naciśnięcie i odpowiedź) oraz `helper.log`
(kliknięcia myszą i problemy z rozpoznaniem przycisków).

- **Przycisk mruga na czerwono, nic się nie dzieje:** sprawdź ustawienie „Sterowniki spotkania powinny być widoczne”.
  W `plugin.log` zobaczysz, którego przycisku nie znaleziono.
- **„Rozpocznij spotkanie” nic nie robi:** w `helper.log` pojawi się lista przycisków z głównego okna Zooma.
  Załóż [Issue](../../issues) i wklej ją. Wtedy dopasuję nazwę.
- **Zatrzymaj udostępnianie / Nagrywaj z menu „Więcej”:** tych elementów Zoom nie daje nacisnąć przez UI Automation,
  więc wtyczka na ułamek sekundy przesuwa tam kursor i klika. Jeśli przypniesz „Nagrywaj” do paska Zooma, mysz nie jest potrzebna.

Szczegóły techniczne i polecenia do ręcznego testowania są w
[`com.ulanzi.zoomctl.ulanziPlugin/README.md`](com.ulanzi.zoomctl.ulanziPlugin/README.md).

## Struktura

```
com.ulanzi.zoomctl.ulanziPlugin/
├── manifest.json            opis wtyczki dla Ulanzi Studio
├── plugin/app.js            połączenie ze Studio, ikony, obsługa naciśnięć
├── helper/
│   ├── ZoomBridge.cs        źródło programu pomocniczego (UI Automation)
│   └── ZoomBridge.exe       skompilowany program pomocniczy
├── property-inspector/      panele ustawień przycisków w Ulanzi Studio
├── tools/build-icons.ps1    generowanie ikon przycisków
├── libs/                    biblioteki Ulanzi do paneli ustawień
├── images/                  ikony
└── node_modules/ws          biblioteka WebSocket
```

## O wtyczce i licencja

Wtyczka jest **darmowa**. Napisałam ją we współpracy z [Claude](https://claude.ai), asystentem AI firmy Anthropic.

Możesz ją bezpłatnie pobierać, instalować i używać, także w pracy. Obowiązują dwa zastrzeżenia:

- **nie wolno jej modyfikować** ani rozpowszechniać zmienionych wersji bez mojej zgody (o zgodę poproś, zakładając [Issue](../../issues)),
- **nie wolno na niej zarabiać**: sprzedawać jej, pobierać opłat za jej udostępnienie ani dołączać do płatnych produktów.

Pełne warunki są w pliku [LICENSE](LICENSE). Dołączona biblioteka `ws` ma własną licencję MIT.

Wtyczka nie jest powiązana z Zoom Video Communications, Inc. ani przez nią wspierana.
