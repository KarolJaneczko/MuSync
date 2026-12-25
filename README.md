# MuSync

A WPF desktop app that backs up a Tidal account data into a SQLite database: playlists (with a history of what
changed between runs), followed artists and the saved collection.

Needs the .NET 10 SDK;

How it is built, how the data is laid out and why: [docs/development.md](docs/development.md).

Todo:

* Wywal DiagnosticMode, chcemy logować wszystko bydesign, może minimal logi.
* Aplikacyjne logi powinny też mieć w klasach przedrostek "App\[...]", np. zamiast Critical na AppCritical
* Dodaj możliwość grupowania playlist po "gatunku" - tworzenie łączonej jednej playlisty z kilku mniejszych
* Dodawanie na playlistach powinno losować kolejność dodawanych utworów jako flaga przy uruchamianiu synchronizacji
* 

