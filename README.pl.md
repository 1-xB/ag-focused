# ag-focused

**ag-focused** uruchamia czasowe sesje skupienia przez AdGuard Home. Podczas sesji blokuje wybrane usługi i domeny tylko dla wskazanych urządzeń, a po jej zakończeniu przywraca zmiany wykonane przez aplikację.

**Wersja 0.1.1** · panel webowy · Docker Compose

Angielska wersja tego poradnika: [README.md](README.md).

## Możliwości

- Jedno konto administratora, ustawiane przy pierwszym uruchomieniu.
- Profile Persistent Clients AdGuard Home z katalogiem usług, wyszukiwaniem, Ulubionymi i własnymi domenami.
- Wybór czasu sesji: 25, 60, 120 minut lub własny czas; jedna aktywna sesja naraz.
- Licznik oparty na czasie zakończenia zapisanym przez serwer.
- Opóźnione i anulowalne żądanie zakończenia sesji.
- Przywracanie wyłącznie zmian ag-focused; ponawianie przywracania po błędzie.
- Odzyskiwanie aktywnej lub niedokończonej sesji po restarcie kontenera.
- Ustawienia i profile przechowywane w SQLite; hasło AdGuarda szyfrowane przez ASP.NET Core Data Protection.
- Wybór języka polski/angielski i jasnego/ciemnego motywu, zapamiętywany lokalnie w przeglądarce.

## Status wersji

Panel zawiera opcję profilu YouTube „Blokuj tylko feed”, a backend obsługuje tokeny rozszerzenia przypisane do klienta. Rozszerzenie jest nadal w budowie: aktualny ekran konfiguracji potrafi zapisać parowanie, ale nie pokazuje statusu sesji ani nie ukrywa elementów YouTube. **Nie polegaj jeszcze na tej opcji jako sposobie ograniczenia YouTube.**

## Wymagania

- Docker Engine i Docker Compose v2.
- Działający AdGuard Home z dostępnym API.
- Urządzenia dodane w AdGuard Home jako **Persistent Clients**.

## Uruchomienie przez Docker Compose

W katalogu repozytorium:

```sh
cp .env.example .env
docker compose up --build -d
```

Otwórz <http://127.0.0.1:8080>. Przy pierwszym uruchomieniu ustaw hasło administratora (12–256 znaków).

Przydatne polecenia:

```sh
docker compose ps
docker compose logs -f ag-focused
docker compose restart ag-focused
docker compose down
```

SQLite i klucze Data Protection są zapisywane w osobnych wolumenach Compose, dlatego zwykłe odtworzenie kontenera nie usuwa konfiguracji ani sesji. **Nie usuwaj wolumenów**, jeśli chcesz zachować dane.

Pełne wyzerowanie wyłącznie testowej instalacji:

```sh
docker compose down -v
docker compose up --build -d
```

`down -v` usuwa bazę, profile, sesje, klucze szyfrujące i hasło administratora. Nie używaj go, jeśli chcesz zachować dane.

## Dostęp z telefonu lub innego urządzenia

Domyślnie panel nasłuchuje tylko na `127.0.0.1`, więc nie jest dostępny z innych urządzeń. Do dostępu zdalnego użyj VPN albo reverse proxy z HTTPS. Nie wystawiaj panelu ani portu 8080 bezpośrednio do Internetu.

Jeżeli reverse proxy kończy HTTPS, skonfiguruj jego zaufany adres przez `ForwardedHeaders__KnownProxies__0`. Dzięki temu aplikacja prawidłowo rozpozna HTTPS i ustawi bezpieczne cookie.

## Pierwsza konfiguracja

### 1. Przygotuj urządzenie w AdGuard Home

Dodaj urządzenie jako **Persistent Client** i zapewnij mu stabilny identyfikator (np. stały adres IP z DHCP). AdGuard Home musi widzieć adres urządzenia, a nie adres routera.

### 2. Połącz ag-focused z AdGuard Home

W panelu wpisz:

- bazowy adres AdGuard Home, np. `http://192.168.1.2:3000` — bez końcówki `/control`;
- login i hasło administratora AdGuard Home.

Zapisz ustawienia i sprawdź połączenie. Hasło jest przechowywane po stronie serwera; po zapisaniu nie trzeba wpisywać go ponownie. Formularz można później otworzyć przyciskiem **Edytuj**.

### 3. Ustaw profil i uruchom sesję

Odśwież listę klientów i rozwiń profil wybranego urządzenia. Usługi wybieraj z katalogu pobranego z AdGuard Home: Ulubione są widoczne od razu, a pozostałe znajdziesz po rozwinięciu sekcji **Pozostałe** i użyciu wyszukiwarki. Własne domeny wpisuj po jednej w wierszu, bez protokołu.

Opcja YouTube „Blokuj tylko feed” jest ustawieniem profilu konkretnego klienta i jest aktywna tylko podczas sesji obejmującej ten profil. Nie można jej łączyć z pełną blokadą usługi YouTube. Rozszerzenie, które ma egzekwować tę opcję w YouTube, nie jest jeszcze ukończone — zobacz sekcję [Status wersji](#status-wersji).

Zaznacz urządzenie, wybierz czas sesji i uruchom skupienie. Wybrane urządzenia dotyczą tylko bieżącej przeglądarki; zapisane profile są trwałe po stronie serwera.

## Sesje i bezpieczeństwo zmian

Odliczanie jest obliczane z serwerowego `endsAt`, więc odświeżenie strony ani restart kontenera nie zerują czasu. Po upływie sesji serwer przywraca zmiany; jeśli AdGuard Home jest niedostępny, ponawia operację i pozostawia sesję w stanie przywracania do czasu powodzenia.

Przerwanie sesji wymaga żądania, odczekania skonfigurowanego opóźnienia i potwierdzenia. Żądanie można anulować. Edycja ustawień i profili jest zablokowana podczas trwającej sesji.

Usługi i reguły DNS mogą zacząć działać z opóźnieniem z powodu cache DNS lub otwartych połączeń. Secure DNS/DoH, Androidowy „Prywatny DNS”, iCloud Private Relay lub VPN mogą omijać AdGuard Home. Sprawdź Query Log AdGuarda, aby potwierdzić, że zapytania pochodzą z właściwego klienta.

## Rozwiązywanie problemów

- **Nie można połączyć się z AdGuard Home:** sprawdź bazowy URL, port, dane logowania i dostępność API z sieci kontenera; użyj przycisku **Sprawdź połączenie**.
- **Klient nie pojawia się na liście:** upewnij się, że jest Persistent Client, a AdGuard Home widzi jego właściwy adres.
- **Domena nadal działa:** sprawdź Query Log, cache DNS, Secure DNS/DoH oraz to, czy wybrałeś właściwe urządzenie.
- **Sesja zgłasza błąd lub pozostaje w przywracaniu:** sprawdź logi kontenera:

  ```sh
  docker compose logs --tail=100 ag-focused
  ```

  Nie publikuj logów zawierających hasła, tokeny ani inne sekrety.

## Programowanie

Wymagany jest SDK .NET 10 oraz Node.js 22.

```sh
dotnet restore ag-focused.sln
dotnet test ag-focused.sln
npm --prefix web ci
npm --prefix web run lint
npm --prefix web run build
npm --prefix extension ci
npm --prefix extension run build
```

Aby uruchomić API lokalnie:

```sh
dotnet run --project src/AgFocused.Api
```

API działa wtedy pod `http://localhost:5163`. Panel developerski uruchom w drugim terminalu:

```sh
npm --prefix web run dev
```

Vite przekazuje żądania `/api` do API. Domyślny adres można zmienić przez `AG_FOCUSED_API_URL`.

Build rozszerzenia tworzy niepodpisane katalogi do instalacji developerskiej w `extension/dist/chromium` i `extension/dist/firefox`. Rozszerzenie nie ma jeszcze popupu ani obsługi strony YouTube.

Automatyczne testy używają atrap AdGuard Home. Przed użyciem na prawdziwej sieci ręcznie sprawdź blokowanie wybranego klienta, zachowanie ręcznych zmian oraz restart kontenera w trakcie sesji. Nie testuj niedostępności AdGuarda na serwerze obsługującym domowników.

## API

Prywatne endpointy wymagają cookie administratora:

- `GET/PUT /api/settings`
- `POST /api/adguard/test`
- `GET /api/clients`
- `GET /api/services`
- `PUT /api/clients/{name}/profile`
- `GET /api/status`
- `POST /api/focus/start`
- `POST /api/focus/stop-request`
- `POST /api/focus/stop-cancel`
- `POST /api/focus/stop-confirm`
- `POST /api/extension/token`
- `GET/DELETE /api/extension/token/{clientName}`

Token rozszerzenia jest jednorazowo zwracany przez endpoint tworzenia/rotacji i ograniczony do klienta wskazanego w żądaniu. `GET /api/extension/status` używa tokenu Bearer i nie wymaga cookie administratora.

Pierwsze ustawienie hasła i logowanie: `GET /api/auth/status`, `POST /api/auth/setup`, `POST /api/auth/login`. Zdrowie API: `GET /api/health`.
