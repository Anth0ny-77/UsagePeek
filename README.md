# UasgePeek

[English](README.en.md) · [Podłączenie narzędzi](#podłączenie) · [Testowanie i paczka](#testowanie-i-paczka)

UasgePeek to wysuwany panel dla **Windows 11**. Najedź na grafitową łezkę przy krawędzi ekranu, żeby sprawdzić limity AI, czas do odnowienia i stan zadań w terminalach. Panel działa w zasobniku bez uprawnień administratora.

<p>
  <img src="docs/limity.png" width="320" align="top" alt="Limity Codex i Claude wraz z czasem do odnowienia">
  <img src="docs/ustawienia.png" width="290" align="top" alt="Wybór narzędzi, języka i okien czasowych">
</p>

*Zrzuty z testów interfejsu zawierają przykładowe dane. Po pierwszym uruchomieniu samodzielnie wybierasz widoczne narzędzia.*

## Uruchomienie

Do kompilacji potrzebujesz Windows 11 z 64-bitowym .NET Framework 4.8 lub 4.8.1 i PowerShella 7. Pobierz kod przez **Code → Download ZIP** i rozpakuj go albo sklonuj repozytorium za pomocą Git.

```powershell
git clone https://github.com/Anth0ny-77/UsagePeek.git
Set-Location UsagePeek
```

Z kodu źródłowego uruchom w PowerShellu 7 w katalogu repozytorium poniższe polecenia.

```powershell
.\build.ps1
.\dist\UasgePeek.exe
```

Pliki `UasgePeek.exe` i `peek.exe` trzymaj razem. Jeżeli masz już skompilowaną paczkę `UasgePeek-Windows.zip`, wypakuj ją w stałym miejscu i uruchom `UasgePeek.exe`. Archiwum **Download ZIP** z GitHuba zawiera kod źródłowy i wymaga kompilacji.

Skrypt korzysta z wbudowanego kompilatora C#. Kompilacja jest lokalna, bez NuGet, Node, WebView i pobierania zależności. Jeśli zasady komputera blokują wykonywanie skryptów, sprawdź ich zawartość i zastosuj zasady swojej organizacji.

## Obsługa panelu

Po pierwszym uruchomieniu szukaj grafitowej łezki z białą kropką przy prawej krawędzi głównego ekranu, nieco powyżej połowy wysokości.

- Najedź na łezkę na około 125 ms. Po opuszczeniu panelu masz około 270 ms na powrót.
- Przytrzymaj lewy przycisk na łezce i przesuń ją wzdłuż brzegu. Przeciągnięcie na drugą połowę monitora zmienia stronę. Przeciągnięcie na inny monitor przenosi panel na ten monitor. Po puszczeniu wyjedź kursorem poza kropkę i najedź ponownie.
- Kliknij **Limity** lub **Zadania**. Dłuższe listy przewijaj kółkiem myszy. Przy wyłączonym przewijaniu nieaktywnych okien w ustawieniach Windows system może nie przekazać kółka nakładce.
- Aby zakończyć, kliknij prawym przyciskiem ikonę w zasobniku i wybierz **Zakończ UasgePeek**.

## Ustawienia i kolejność

Kliknij koło zębate po prawej. Wybierz **PL** lub **EN** u góry ustawień. Na początku lista **Limity** jest pusta. Włącz wybrane narzędzia, a dla ChatGPT / Codex i Claude wybierz osobno **5 godz.**, **Tydzień** lub **Oba**. Włączanie wiersza określa widoczność, połączenie z klientem opisano niżej. Wybór pojedynczego okna odfiltrowuje pozostałe. Brak wskazanego okna daje „Brak danych” po połączeniu.

Przełącznik **Pokaż zakładkę Zadania** steruje widocznością zakładki. Lista zadań może pokazać aktywne sesje także tych narzędzi, których limitów nie śledzisz. Wyłączenie zakładki nie odinstalowuje hooków. Zatwierdź widok znakiem ✓. Żeby zmienić kolejność, złap wiersz w **Limity**, przeciągnij go nad lub pod inny i puść przy linii wstawiania. Ustawienia zapisują się automatycznie.

Łezka używa koloru #313237. Napisy mają rozmiar 15 i 16 pikseli logicznych oraz krój Segoe UI Semibold. Podczas transformacji aplikacja wykorzystuje zegar Windows o wysokiej precyzji z okresem 8 ms (awaryjnie DwmFlush), bufor obrazu i warstwę z tekstem. Rzeczywista płynność zależy od ekranu i obciążenia systemu.

**Uruchamiaj z Windows** tworzy skrót UasgePeek.lnk w [Autostarcie bieżącego użytkownika](https://support.microsoft.com/en-us/windows/experience/startup-boot/configure-startup-applications-in-windows). Przełącznik usuwa ten skrót po wyłączeniu. Umieść aplikację w docelowym katalogu przed włączeniem autostartu. Po przeniesieniu uruchom ją z nowej ścieżki i włącz opcję ponownie.

## Co pokazują dane

W **Ustawienia → Widok limitów** wybierz **Wykorzystano** lub **Pozostało** osobno dla każdego narzędzia i dla Claude Fable. Domyślnie panel pokazuje wykorzystanie. Pasek i procent pokazują tę samą wartość. Przykładowo przy zużyciu 32% zobaczysz „wyk. 32%” albo „poz. 68%”. „za …” liczy czas według daty resetu dostawcy. Po resecie poprzednia wartość znika. Nie ma przeliczania kosztu, pozostałych tokenów ani rozmiaru kontekstu na procent subskrypcji. „Niepołączone” oznacza brak źródła, „Brak danych” oznacza niedostępną metrykę. Nie ma wbudowanej symulacji w wersji użytkowej.

| Źródło | Usage | Zadania |
| --- | --- | --- |
| [Codex App Server](https://learn.chatgpt.com/docs/app-server) i [hooki Codex](https://learn.chatgpt.com/docs/hooks) | Okna zwrócone dla Codex przy logowaniu ChatGPT. 300 minut daje „5 godz.”, 10080 daje „Tydzień”. Inne długości w minutach. | Identyfikator sesji, projekt, stan i model z hooka. Standardowe hooki nie gwarantują effort. |
| [Claude Code statusLine](https://code.claude.com/docs/en/statusline) i [hooki](https://code.claude.com/docs/en/hooks) | `rate_limits.five_hour` i `seven_day` o ile są w zdarzeniu. | Hooki przekazują stan. Status line aktualizuje `model.id` i `effort.level` po identyfikatorze sesji. Według aktualnego kontraktu brak obiektu effort w status line oznacza model bez tego parametru. |
| [Gemini CLI](https://geminicli.com/docs/hooks/reference/) | Bez liczbowych limitów subskrypcji w użytych hookach. | Cykl tury oraz model z `BeforeModel`. Poziom myślenia tylko gdy klient wysłał `thinkingConfig.thinkingLevel`. |
| [OpenCode 2](https://opencode.ai/docs/build/plugins/server/) | Wykryci dostawcy oddzielnie. Brak wspólnego limitu. | Wtyczka serwera przekazuje model i dostawcę z hooka kontekstu, jawny parametr reasoningEffort i [zdarzenia wykonania](https://opencode.ai/docs/build/api). Zależne od wersji eksperymentalnego strumienia i pól identyfikujących sesję. |
| [Claude Fable](https://support.claude.com/en/articles/15424964-claude-fable-models-on-your-plan) | Osobny wiersz pod Claude. Wpis ręczny na podstawie dedykowanego limitu Fable, jeżeli jest widoczny na Twoim planie. | Faktyczny model w sesji Claude Code pochodzi ze zdarzenia. |
| CMD, Windows PowerShell | Nie dotyczy | Zadania uruchomione przez `peek.exe`, nazwa, katalog i kod zakończenia. |

Panel pokazuje ostatnie otrzymane zdarzenia. Nie przechwytuje już otwartych terminali, nie przeszukuje transkrypcji i nie odtwarza historii po restarcie. Nazwą sesji jest krótki identyfikator. Dane z kolejnych zdarzeń aktualizują ten sam wiersz. Zmiana modelu będzie widoczna po jej zgłoszeniu przez narzędzie. Podagenci używający wspólnego identyfikatora nie są rozróżniani.

## Podłączenie

### Połączenia i modele

Otwórz **Ustawienia → Połączenia i modele**. Kliknij **Podłącz** przy Codex, Claude Code lub Gemini CLI. Włączysz też odpowiedni wiersz w zakładce **Limity** oraz zakładkę Zadania. Program dopisze obsługę zdarzeń do pliku użytkownika (ścieżki w tabeli poniżej), zachowa wcześniejsze wpisy oraz utworzy obok kopię z końcówką `.uasgepeek-<id>.bak`. Wybranie **Odłącz** usuwa własne procedury UasgePeek. Oba pliki EXE muszą być obok siebie. Przy uruchomieniu z innej lokalizacji ponownie podłącz integrację.

- **Codex** wymaga [zatwierdzenia hooków](https://learn.chatgpt.com/docs/hooks). W aplikacji desktopowej sprawdź **Settings → Hooks**, a w terminalu wpisz `/hooks`. Po włączeniu wyślij nową wiadomość. W razie potrzeby otwórz nową sesję lub wznów istniejącą.
- **Claude Code** korzysta z hooków sesji. [Lokalne sesje zakładki Code w Claude Desktop](https://code.claude.com/docs/en/desktop) korzystają ze wspólnych ustawień. Zwykłe rozmowy w Claude i zdalne sesje nie muszą wysyłać tych zdarzeń. Jeśli nie masz już własnej linii statusu, program doda jej obsługę w CLI. Przy wykryciu własnej linii statusu pozostawi ją bez zmian.
- **Gemini CLI** przekazuje zdarzenia po rozpoczęciu kolejnej sesji.

Po otwarciu zakładki **Zadania** UasgePeek sprawdza lokalny App Server nie częściej niż raz na 20 sekund w czasie korzystania z zakładki. Jeżeli jest dostępne lokalne gniazdo, próbuje połączenia z działającym serwerem przez app-server proxy. Sprawdza do 24 ostatnich wątków CLI, VS Code i App Server przez `thread/list` i ostatnią turę przez `thread/turns/list` z opcją `itemsView: notLoaded`. Przy braku stanu na żywo akceptuje tylko jawne `inProgress` z niedawno zaktualizowanego wątku (do 5 minut). Odrębny App Server może nie znać trwającej sesji. Zdarzenia hooków mają pierwszeństwo. Widoczność otwartego CMD w Menedżerze zadań nie potwierdza stanu tury.

### Bez instalowania CLI

- **Codex Desktop**. Uruchom aplikację i włącz wiersz ChatGPT / Codex. W przypadku braku oddzielnego CLI UasgePeek szuka pliku codex.exe uruchomionego z pakietu OpenAI.Codex w WindowsApps. Próbuje standardowych wywołań App Server. Dostęp zależy od wersji aplikacji i aktywnego logowania. Nie dotyczy to wszystkich instalacji zwykłego ChatGPT. Brak uprawnień lub odpowiedzi nie powoduje wyświetlenia przykładowego wyniku.
- **Claude Desktop, Claude Fable i ChatGPT**. Jeżeli integracja nie udostępnia metryki, otwórz Usage w ustawieniach dostawcy. W UasgePeek wybierz **Połączenia i modele → Limity z aplikacji → Dodaj**. Wybierz okno, określ czy przepisujesz zużyty czy pozostały procent, wpisz wartość oraz lokalną datę i godzinę odnowienia. Sposób prezentacji zależy od ustawienia **Widok limitów**. Gwiazdka oznacza wpis ręczny, który można poprawić albo usunąć w tym samym oknie. Automatyczny odczyt tego samego limitu ma pierwszeństwo. Ręczne wartości nie odświeżają się same i przestają być widoczne po resecie.
- **Fable w Claude** włącza lub ukrywa osobny wiersz. Włącz najpierw Claude. Wiersz pojawia się domyślnie po wykryciu planu Max lub Ultra przez [claude auth status](https://code.claude.com/docs/en/cli-reference), aktywnej sesji z modelem Fable lub ważnego wpisu ręcznego. Samo rozpoznanie planu nie dostarcza procentu. Aby go dodać, wybierz **Limity z aplikacji → Dodaj** i wskaż Fable. Ręczny wybór ma pierwszeństwo. Na pozostałych planach możesz go włączyć samodzielnie. Podawaj tylko procent z [osobnego limitu Fable](https://support.claude.com/en/articles/11647753-how-do-usage-and-length-limits-work). Ogólny Weekly nie ujawnia tej wartości. Gdy plan nie pokazuje tego limitu, pozostaw „Brak danych”.

### Limity Codex

Jeśli używasz Codex CLI, zaloguj się przez ChatGPT, korzystając ze zwykłego mechanizmu klienta. Panel sam wykrywa natywny plik wykonywalny globalnej instalacji npm w katalogu AppData. Dla innej instalacji wskaż zaufany plik **codex.exe** przed uruchomieniem panelu. Zamknij wcześniejszą instancję w zasobniku.

```powershell
$env:UASGEPEEK_CODEX = 'C:\Tools\Codex\codex.exe'
.\dist\UasgePeek.exe
```

UasgePeek rozpoczyna krótką sesję JSON-RPC przez standardowe wejście i wyjście, używa `account/read` z wyłączonym odświeżaniem oraz `account/rateLimits/read`. Czyta koszyk Codex albo widok zgodności z pojedynczym koszykiem. Odczyt przy starcie i podczas korzystania z panelu co pięć minut po udanym odczycie, po nieudanym najwcześniej za 45 sekund. Dostęp w aplikacji ChatGPT lub rozszerzeniu edytora nie gwarantuje logowania w CLI. Błąd połączenia, brak klienta lub brak konta nie tworzą przykładowych wartości.

### Zdarzenia agentów i limity Claude Code

Poniższy generator jest alternatywą dla przycisków w aplikacji. W katalogu źródeł po kompilacji albo w rozpakowanej paczce uruchom generator dla wybranego narzędzia. Pomiń parametr, aby wygenerować wszystkie fragmenty.

```powershell
.\integrations\connect.ps1 -Tool claude
# Pozostałe wartości: codex, gemini, opencode, all
```

Skrypt zapisuje fragmenty w `build\connections`. Nie otwiera ustawień agentów. Scal wygenerowane sekcje z konfiguracją użytkownika, zachowując istniejące tablice hooków i wtyczek. Po przeniesieniu plików wygeneruj ścieżki ponownie. Nie publikuj lokalnych fragmentów.

| Fragment | Docelowa konfiguracja |
| --- | --- |
| `codex.json` | `%USERPROFILE%\.codex\hooks.json` albo katalog CODEX_HOME. Po wznowieniu sprawdź zaufanie do hooków przez `/hooks`. |
| `claude.json` | `%USERPROFILE%\.claude\settings.json`. Sekcja `statusLine` wyświetla identyfikator modelu w CLI. Jeśli masz własną linię statusu, zachowaj ją i przekaż kopię jej wejścia JSON do `peek.exe hook claude`, pomijając jego wyjście. |
| `gemini.json` | `%USERPROFILE%\.gemini\settings.json`. |
| `opencode.json` | Dodaj wpis `plugins` do konfiguracji OpenCode 2. Zachowaj wygenerowany obok katalog `opencode` z modułem i manifestem. Wtyczka używa SDK hosta `@opencode/plugin`. |

Uruchom panel przed nową sesją agenta. Hooki działają tylko w klientach, które wczytały te ustawienia. W razie braku zdarzeń sprawdź zgodę klienta na hooki, ścieżkę do pomocnika oraz wersję narzędzia. Aby odłączyć integrację, usuń z konfiguracji tylko dopisane wpisy.

### Zadania w terminalach

Z PowerShella w katalogu repozytorium można wykonać oba przykłady. Po rozpakowaniu ZIP użyj `.\peek.exe` zamiast `.\dist\peek.exe`.

```powershell
.\dist\peek.exe cmd "Test CMD" "ping -n 5 127.0.0.1"
.\dist\peek.exe powershell "Test PowerShell" 'Start-Sleep -Seconds 5'
```

W CMD użyj podwójnych cudzysłowów wokół obu argumentów. Uruchamiaj wyłącznie własne, zaufane polecenia. Nie przekazuj sekretów w wierszu polecenia ani w nazwie zadania. Pomocnik działa w bieżącym katalogu, uruchamia CMD z /d albo Windows PowerShell bez profilu i zwraca kod zakończenia. W skryptach wieloetapowych ustawiaj jawnie `exit`, jeśli rezultat ma zależeć od wcześniejszego etapu.

**Pracuje** wynika z rozpoczęcia komendy lub zdarzenia agenta. **Idle** oznacza stan oczekiwania między turami. **Zakończone** wymaga potwierdzonego kodu 0 polecenia. **Błąd** oznacza błąd startu, kod niezerowy albo sygnał awarii agenta. Koniec sesji usuwa wiersz. Bez dalszych zdarzeń wpisy wygasają po 150 s dla terminala, 30 min dla pracującego agenta i godzinie dla pozostałych sesji. Trwające polecenia odnawiają wpis co minutę. Wygaszenie nigdy nie potwierdza sukcesu.

## Prywatność i architektura

- Pozycja, wybory użytkownika i ręczne odczyty limitów trafiają do `dock.json` i `preferences.json` w `%LOCALAPPDATA%\UasgePeek`. Konfiguracja hooków zmienia się tylko po użyciu odpowiedniego przycisku. Brak własnego serwera HTTP i telemetrii.
- Narzędzia mogą przekazywać hookom pełny JSON ze szczegółami tury. Pomocnik przetwarza go w pamięci, wybiera metadane i wysyła je lokalnym potokiem Windows ograniczonym do bieżącego użytkownika. Nie utrwala wejścia, treści rozmów ani logów.
- Uwierzytelnianie pozostaje po stronie oficjalnego klienta. Obecne adaptery nie przyjmują i nie zapisują sekretów. Przyszłe integracje wymagające samodzielnych poświadczeń powinny korzystać z Windows Credential Manager.
- `src/Data.cs` definiuje rejestr adapterów oraz format zdarzenia. `Store.cs` obsługuje oddzielne zbiory limitów i zadań. `Codex.cs` obsługuje RPC, `Bridge.cs` obsługuje potok oraz CLI. Dodaj adapter, wpis w rejestrze i PNG o nazwie identyfikatora w `assets`.
- `Surface.cs`, `Renderer.cs` i `App.cs` odpowiadają za pozycję, animację i jedno natywne okno warstwowe. [Windows przekazuje kliknięcia przez piksele o zerowym kanale alfa](https://learn.microsoft.com/en-us/windows/win32/winmsg/window-features#layered-windows).

## Testowanie i paczka

Zamknij działającą kopię z zasobnika przed kompilacją. Testy okna wymagają aktywnej sesji graficznej Windows.

```powershell
.\build.ps1 -Test -Package
.\build\tests.exe --codex
```

Pierwsze polecenie sprawdza zdarzenia, dwa kody wyjścia dla obu powłok, potok, zmianę modelu, brak metryk, pozycjonowanie i natywne okno. Wysyła komunikaty z symulowaną pozycją bez poruszania kursorem użytkownika. Zapisuje obrazy **z syntetycznymi danymi testowymi** w `build` oraz paczkę `build\UasgePeek-Windows.zip`. Drugie opcjonalnie sprawdza dostęp do Codex i wypisuje tylko stan połączenia i liczbę okien. Testy ustawień i konfiguracji używają wyłącznie plików w katalogu build. Polecenie .\build\tests.exe --desktop pozwala dodatkowo sprawdzić wykrywanie uruchomionego pakietu Codex i odpowiedź RPC bez drukowania treści sesji. Wydanie nie jest podpisane cyfrowo.

Do testu fizycznego przeciągnij kropkę na drugi monitor z innym DPI, ustaw blisko dolnego rogu, otwórz obie zakładki, zamknij z zasobnika i uruchom ponownie. Sprawdź położenie po odłączeniu monitora. Przy braku zapamiętanego ekranu panel używa głównego.

## Licencja

Kod UasgePeek jest dostępny na [licencji MIT](LICENSE). Pochodzenie znaków dostawców opisuje [NOTICE.md](NOTICE.md).
