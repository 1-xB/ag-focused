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

Po uruchomieniu API endpoint kontrolny jest dostępny pod `http://localhost:5163/api/health` i zwraca `{"status":"ok"}`.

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

`profile` jest zawsze obecny; nowy klient ma puste listy `services` i `customDomains`. `lastSynchronizedAt` jest `null`, jeśli lista klientów nie była jeszcze synchronizowana.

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

`POST /api/auth/setup` ustawia hasło administratora tylko raz. Hasło musi mieć 12–256 znaków i jest przechowywane jako hash przez ASP.NET Core `PasswordHasher`. `POST /api/auth/login` ustawia cookie `HttpOnly`, `SameSite=Lax` z 12-godzinnym czasem życia; w development `Secure` odpowiada schematowi żądania, a poza development jest zawsze włączone. Logowanie ma limit 5 prób na minutę na adres IP. `POST /api/auth/logout` unieważnia cookie.

Pozostałe endpointy wymagają uwierzytelnienia cookie: `GET/PUT /api/settings`, `POST /api/adguard/test`, `GET /api/clients`, `PUT /api/clients/{name}/profile`, `GET /api/status`, `POST /api/focus/start`, `POST /api/focus/stop-request`, `POST /api/focus/stop-cancel` i `POST /api/focus/stop-confirm`. Odpowiedzi błędów używają `ProblemDetails`; przedwczesny `stop-confirm` zwraca `409` wraz z `confirmAvailableAt`. Zmiana ustawień i profili jest odrzucana, gdy istnieje sesja w toku.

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
