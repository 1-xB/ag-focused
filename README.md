# ag-focused

**ag-focused** uruchamia czasowe sesje skupienia przez AdGuard Home. Podczas sesji blokuje wybrane usługi i domeny tylko dla wskazanych urządzeń, a po jej zakończeniu przywraca zmiany wykonane przez aplikację.

**Wersja 0.1.0** · panel webowy · Docker Compose

## Możliwości

- Jedno konto administratora, ustawiane przy pierwszym uruchomieniu.
- Profile trwałych klientów AdGuard Home: blokowane usługi i własne domeny.
- Sesje 25, 60, 120 minut lub własny czas; jedna aktywna sesja naraz.
- Licznik oparty na czasie zakończenia zapisanym przez serwer.
- Opóźnione i anulowalne żądanie zakończenia sesji.
- Przywracanie wyłącznie zmian ag-focused; ponawianie przywracania po błędzie.
- Odzyskiwanie aktywnej lub niedokończonej sesji po restarcie kontenera.
- Ustawienia i profile przechowywane w SQLite; hasło AdGuarda szyfrowane przez ASP.NET Core Data Protection.
- Zaznaczenie urządzeń zapamiętywane w danej przeglądarce.

### Poza zakresem 0.1

Rozszerzenie przeglądarkowe „bez feed” dla YouTube, historia sesji oraz eksport/import są planowane na później. Rozszerzenie przeglądarkowe należy do planowanego zakresu 0.2.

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

### 3. Ustaw profil

Odśwież listę klientów, rozwiń profil wybranego urządzenia i wpisz:

- identyfikatory usług AdGuard Home, po jednym w wierszu;
- własne domeny, po jednej w wierszu, bez protokołu.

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

Automatyczne testy używają atrap AdGuard Home. Przed użyciem na prawdziwej sieci ręcznie sprawdź blokowanie wybranego klienta, zachowanie ręcznych zmian oraz restart kontenera w trakcie sesji. Nie testuj niedostępności AdGuarda na serwerze obsługującym domowników.

## API

Prywatne endpointy wymagają cookie administratora:

- `GET/PUT /api/settings`
- `POST /api/adguard/test`
- `GET /api/clients`
- `PUT /api/clients/{name}/profile`
- `GET /api/status`
- `POST /api/focus/start`
- `POST /api/focus/stop-request`
- `POST /api/focus/stop-cancel`
- `POST /api/focus/stop-confirm`

Pierwsze ustawienie hasła i logowanie: `GET /api/auth/status`, `POST /api/auth/setup`, `POST /api/auth/login`. Zdrowie API: `GET /api/health`.
