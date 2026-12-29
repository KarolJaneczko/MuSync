# MuSync

A WPF desktop app that backs up a Tidal account data into a SQLite database: playlists (with a history of what
changed between runs), followed artists and the saved collection, which is removed from Tidal once it is in the
database. It also keeps one playlist on Tidal, `MuSync-All`, with the songs of all the playlists it backs up.

Needs the .NET 10 SDK;

How it is built, how the data is laid out and why: [docs/development.md](docs/development.md).

Todo:

* Aplikacyjne logi powinny też mieć w klasach przedrostek "App\[...]", np. zamiast Critical na AppCritical
* Dodaj możliwość grupowania playlist po "gatunku" - tworzenie łączonej jednej playlisty z kilku mniejszych
* Dodawanie na playlistach powinno losować kolejność dodawanych utworów jako flaga przy uruchamianiu synchronizacji
* Appsettings: "Sync_Playlists" -> "IgnoredPlaylists", chcemy potem obsłużyć to jako encja w pliku .db, modyfikowanie ignorowanych fraz nazw playlist z poziomu aplikacji. Może jakaś ogólna tabela typu App_Configurations albo App_Dictionaries (dla list wartości po kluczu głównym do App_Configurations) 

