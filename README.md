# ag-focused

## Zakres wersji 0.1

Wersja 0.1 dostarcza panel webowy do czasowego włączania blokad AdGuard Home dla wybranych klientów. Obejmuje:

- pierwsze ustawienie hasła administratora, logowanie i wylogowanie;
- konfigurację połączenia z AdGuard Home oraz test połączenia;
- pobieranie klientów i konfigurację ich profili: blokowane usługi oraz własne domeny;
- sesję z presetami 25, 60 i 120 minut oraz własnym czasem;
- licznik wyliczany z czasu zakończenia sesji i obsługę jednej aktywnej sesji;
- opóźnione, anulowalne żądanie przerwania sesji;
- zapis snapshotu i zmian sesji oraz przywracanie wyłącznie zmian wykonanych przez ag-focused;
- ponawianie przywracania i odzyskiwanie niedokończonych operacji po restarcie;
- panel React dostarczany przez API oraz uruchamianie w Dockerze z trwałą bazą i kluczami Data Protection.

Wersja 0.1 nie obejmuje rozszerzenia przeglądarkowego, trybu „bez feed”, historii sesji ani eksportu/importu. Te funkcje są poza zakresem pierwszego wydania; tryb „bez feed” dla YouTube jest planowany na wersję 0.2.

Wydanie 0.1 uznajemy za gotowe po sprawdzeniu obowiązkowych scenariuszy: restartu kontenera podczas sesji, niedostępności AdGuarda przy rozpoczęciu i kończeniu sesji, zachowania ręcznych zmian wprowadzonych w trakcie sesji, ochrony globalnych blokad klienta oraz odrzucenia przedwczesnego potwierdzenia przerwania.

## Programowanie lokalne

Wymagany jest SDK .NET 10.

```sh
dotnet restore ag-focused.sln
dotnet build ag-focused.sln
dotnet test ag-focused.sln
dotnet run --project src/AgFocused.Api
```

API jest dostępne pod `http://localhost:5163`; endpoint kontrolny `/api/health` zwraca `{"status":"ok"}`. Panel developerski uruchom w drugim terminalu:

```sh
cd web
npm ci
npm run dev
```

Vite przekazuje żądania `/api` do `http://localhost:5163`. Inny adres backendu można podać przez `AG_FOCUSED_API_URL`.

## Kontrakty API

Odpowiedź `GET /api/clients` ma postać:

```json
{
  "clients": [
    {
      "name": "Telefon",
      "identifiers": ["192.168.1.20"],
      "profile": {
        "services": ["service-id"],
        "customDomains": ["example.org"]
      }
    }
  ],
  "lastSynchronizedAt": "2026-12-31T15:00:00Z"
}
```

`profile` jest zawsze obecny; nowy klient ma puste listy `services` i `customDomains`. Lista klientów jest pobierana na żywo, a `lastSynchronizedAt` podaje czas udanej odpowiedzi i nie jest osobno zapisywany w bazie.

Odpowiedź `GET /api/status` ma postać `{"session": null}`, gdy nie ma bieżącej sesji. W przeciwnym razie `session` zawiera identyfikator, status, czasy UTC, klientów oraz pola żądania przerwania:

```json
{
  "session": {
    "id": "00000000-0000-0000-0000-000000000001",
    "status": "active",
    "startedAt": "2026-12-31T15:00:00Z",
    "endsAt": "2026-12-31T15:25:00Z",
    "clientNames": ["Telefon"],
    "stopRequestedAt": null,
    "stopConfirmAvailableAt": null,
    "warning": null
  }
}
```

Statusy sesji są serializowane jako małe litery: `starting`, `active`, `restoring`, `completed`, `cancelled` lub `failed`.

### Logowanie i endpointy

`GET /api/auth/status` informuje, czy wymagane jest pierwsze ustawienie hasła. `POST /api/auth/setup` ustawia hasło administratora tylko raz. Hasło musi mieć 12–256 znaków i jest przechowywane jako hash przez ASP.NET Core `PasswordHasher`. `POST /api/auth/login` ustawia cookie `HttpOnly`, `SameSite=Lax` z 12-godzinnym czasem życia; `Secure` odpowiada schematowi żądania. Za reverse proxy zaufany adres i `X-Forwarded-Proto` konfiguruje `ForwardedHeaders__KnownProxies__0`. Logowanie ma limit 5 prób na minutę na adres IP. `POST /api/auth/logout` unieważnia cookie.

Pozostałe endpointy wymagają uwierzytelnienia cookie: `GET/PUT /api/settings`, `POST /api/adguard/test`, `GET /api/clients`, `PUT /api/clients/{name}/profile`, `GET /api/status`, `POST /api/focus/start`, `POST /api/focus/stop-request`, `POST /api/focus/stop-cancel` i `POST /api/focus/stop-confirm`. Odpowiedzi błędów używają `ProblemDetails`; przedwczesny `stop-confirm` zwraca `409` wraz z `confirmAvailableAt`. Zmiana ustawień i profili jest odrzucana, gdy istnieje sesja w toku.

Po zapisaniu konfiguracji AdGuard Home formularz jest zwinięty; można go otworzyć przyciskiem „Edytuj” albo osobno sprawdzić połączenie. Hasło pozostaje zapisane po stronie serwera i nie trzeba wpisywać go ponownie. Zaznaczone urządzenia są zapamiętywane lokalnie w danej przeglądarce.

### Konfiguracja AdGuard Home podczas developmentu

Ustawienia AdGuard Home są przechowywane w SQLite. Hasło jest szyfrowane przez ASP.NET Core Data Protection przed zapisem i nigdy nie trafia do publicznego DTO; DTO zwraca jedynie informację, czy hasło jest skonfigurowane. Przy aktualizacji `null` zachowuje dotychczasowe hasło, a pusty tekst je usuwa. URL wskazuje bazowy adres AdGuard Home, np. `http://adguard.local:3000` — bez końcówki `/control`. Używaj HTTPS albo zaufanej sieci/VPN, ponieważ uwierzytelnienie API AdGuarda korzysta z HTTP Basic.

Warstwa integracji pobiera trwałych klientów przez `GET /control/clients`; automatycznie wykrywani klienci nie są zwracani jako profile do konfiguracji.

Integracja pozwala pobrać szczegóły klienta po dokładnej nazwie, w tym identyfikatory, tryb globalnych blokad, aktywne usługi, harmonogram oraz pełne dane odpowiedzi AdGuarda do późniejszego bezpiecznego zachowania pozostałych pól. Reguły użytkownika są odczytywane z `GET /control/filtering/status` i zapisywane jako cała lista przez `POST /control/filtering/set_rules`. Test połączenia wykonuje `GET /control/status`; błędy HTTP i niedostępność serwera są zgłaszane jako `AdGuardIntegrationException`.

### Baza i klucze Data Protection

Przy starcie aplikacja automatycznie stosuje migracje EF Core. Domyślna baza SQLite i katalog kluczy Data Protection znajdują się osobno pod `LocalApplicationData/ag-focused`; ich ścieżki można ustawić przez `Database__Path` i `DataProtection__KeysPath`. W kontenerze należy zamontować ścieżkę kluczy jako trwały wolumen oddzielny od wolumenu bazy.

Narzędzie migracji jest przypięte w `dotnet-tools.json`. Po sklonowaniu repozytorium uruchom `dotnet tool restore`; migracje można dodawać przez `dotnet tool run dotnet-ef migrations add <Nazwa> --project src/AgFocused.Api --startup-project src/AgFocused.Api`.

### Nakładanie i cofanie zmian sesji

`FocusMutationPlanner` buduje plan wyłącznie na podstawie odczytów. Weryfikuje klienta i ustawienia globalne ponownie przed zapisem. Klient korzystający z globalnych blokad przechodzi na listę własną z sumą globalnych i sesyjnych usług; harmonogram klienta jest wyłączany tylko na czas sesji.

Reguły domen są dopisywane między `! ag-focused start` i `! ag-focused end`. Nazwy klientów w `$client` mają escapowane backslashe, apostrofy, przecinki i pionowe kreski; niepoprawne domeny i znaki sterujące są odrzucane.

`FocusSessionMutationService` zapisuje snapshot i postęp każdej operacji przed/po wywołaniu AdGuarda. Przy przywracaniu usuwa tylko usługi dodane przez sesję oraz własny blok reguł. Ręczne zmiany poza tym blokiem i pozostałe pola klienta są zachowywane. Niepełne przywracanie pozostawia sesję w stanie `restoring`, aby można je było ponowić.

### Cykl życia sesji

`FocusSessionLifecycleService` przyjmuje dodatni czas trwania, wylicza czasy UTC i uruchamia plan z aktualnym snapshotem. Jednoczesny start jest blokowany w aplikacji oraz przez unikalny slot w SQLite, zwalniany dopiero po przejściu do statusu końcowego. Dozwolone przejścia statusów są walidowane.

`FocusSessionRecoveryWorker` sprawdza zapisane sesje co sekundę. Po restarcie wycofuje niedokończone `starting`, pozostawia przyszłe `active` i przywraca wygasłe `active` oraz `restoring`. Błędy przywracania są logowane i ponawiane po 5, 10, 20, 40, 80, 160, a następnie co najwyżej 300 sekund; sesja pozostaje w `restoring` aż do powodzenia.

### Docker

Domyślne Compose publikuje panel tylko na `127.0.0.1:8080`. Zbuduj i uruchom:

```sh
cp .env.example .env
docker compose up --build -d
```

Wolumen `ag-focused-data` przechowuje SQLite, a osobny `ag-focused-data-protection` klucze szyfrujące. Po pierwszym uruchomieniu ustaw hasło administratora w panelu. Dostęp z innych urządzeń konfiguruj wyłącznie przez VPN albo reverse proxy HTTPS. Za reverse proxy dodaj jego zaufany adres IP przez `ForwardedHeaders__KnownProxies__0`, aby aplikacja poprawnie rozpoznawała HTTPS i wystawiała bezpieczne cookie.

### Weryfikacja checklisty 0.1

Automatyczne testy pokrywają: odrzucenie przedwczesnego `stop-confirm`, zachowanie ręcznych zmian i globalnych blokad na atrapach AdGuarda, błędy startu/przywracania oraz odzyskiwanie sesji przed i po `ends_at`. Pełny zestaw uruchomisz przez `dotnet test ag-focused.sln`.

Testy wymagające prawdziwej sieci i własnego AdGuard Home pozostają do wykonania przed wdrożeniem: restart rzeczywistego kontenera przed i po `ends_at`, przerwa w dostępności prawdziwego AdGuarda oraz potwierdzenie, że urządzenia domowników nie zmieniają zachowania. Nie są oznaczone jako zaliczone przez testy atrap.
