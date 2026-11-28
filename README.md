# Baldur's Gate 3 Modding Dashboard (Single EXE)

Natív Windows asztali (WPF / .NET 8) egyfájlos alkalmazás Baldur's Gate 3 moddoláshoz — sötét RPG-ihletésű vagy átlátszó (RocketDock-stílusú) felülettel, nagy kártyákkal, kompakt négyzetráccsal és automatikus GitHub-frissítéssel.

## Indítás és automatikus frissítés

Kattints duplán a `BG3ModdingDashboard.exe` fájlra.
- Nincs szükség böngészőre vagy külön szerverre.
- Első indításkor az `.exe` mellé létrejön a `dashboard_config.json`, amely megőrzi az összes gombot, jegyzetet, teendőt és az ablak/dokk pontos pozícióját is.
- **Automatikus frissítés induláskor:** Minden indításkor ellenőrzi a [GitHub Releases](https://github.com/kobalint/BG3ModdingDashboard/releases) legújabb verzióját. Ha újabb `BG3ModdingDashboard.exe` érhető el, automatikusan letölti, kicseréli önmagát és újraindul — a `dashboard_config.json` érintetlen marad. A felső verziógombra (`v1.1.0`) jobb klikkelve ez ki-/bekapcsolható, bal klikkel pedig azonnal ellenőrizhető.

## Fő funkciók

- **RocketDock mód (`Ctrl+D`) & Szélhez tapasztás:** Válts át lebegő ikonsávra, húzd a képernyő bármelyik széléhez (*Fent*, *Lent*, *Bal oldal*, *Jobb oldal*), ahol automatikusan megtapad és vízszintes/függőleges elrendezésre vált — vagy hagyd szabadon bárhol a képernyőn. Következő induláskor pontosan ugyanott és ugyanabban a módban nyílik meg.
- **Átlátszó üveg (Glass) dizájn (`Ctrl+G`):** RocketDock-szerű áttetsző háttér mind a Dokk sávban, mind a teljes/kompakt Dashboard nézetben (állítható átlátszósággal és *Mindig felül* rögzítéssel).
- **Drag & Drop hozzáadás:** Húzz közvetlenül az ablakba vagy a Dokk sávra mappákat, `.exe` / `.lnk` / `.url` fájlokat vagy böngészőből URL linkeket.
- **Eredeti és témázott alkalmazás-ikonok:** Válassz a valódi Windows programikon (`Eredeti app`), a kártya kiemelő színére átszínezett duotón verzió (`Témázott app`) és a beépített vektoros RPG ikonok (`Vektoros`) között.
- **Kompakt négyzetrács (`Ctrl+M`):** Kisebb ablakokhoz optimalizált négyzetes csempék.
- **Baldur's Gate 3 Split gomb:** Két külön kattintható fél (*Vulkan / Main* és *DX11*) saját munkakönyvtárral (`WorkingDirectory`), a Dokk módban is külön gyorsgombokkal.
- **Modding Jegyzet & TODO panel:** Összecsukható oldalsáv teendőlistával és automatikusan mentett több soros gyorsjegyzettel (`Ctrl+S`).

## Fejlesztői build és GitHub kiadás

- Helyi egyfájlos fordítás: `build_exe.bat`
- Új GitHub kiadás publikálása: `release_github.bat v1.2.0` (vagy `v*` git tag push a GitHub Actions workflow-hoz).
