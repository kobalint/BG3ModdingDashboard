# Baldur's Gate 3 Modding Dashboard (Single EXE)

Natív Windows asztali (WPF / .NET 8) egyfájlos alkalmazás Baldur's Gate 3 moddoláshoz — sötét RPG-ihletésű felülettel, nagy gomb-kártyákkal és szervermentes indítással.

## Indítás

Kattints duplán a `BG3ModdingDashboard.exe` fájlra.
- Nincs szükség böngészőre vagy külön Python/web szerverre.
- Első indításkor az `.exe` mellé automatikusan létrejön a `dashboard_config.json` fájl az előre feltöltött magyar alapbeállításokkal.
- A `.exe` mellé másolt vagy szerkesztett `dashboard_config.json` minden módosítást automatikusan megőriz.

## Fő funkciók

- **Nagy, könnyen kattintható kártya-gombok:** Szekciókra bontva (*Játék & Eszközök*, *Modprojektek*, *3D & Art Mappák*, *Egyéb / Egyedi gombok*), élő kereséssel (`Ctrl+K`).
- **Baldur's Gate 3 Split gomb:** Két 50%–50% arányban osztott, külön kattintható fél (*Vulkan / Main* és *DX11*) saját `.exe` útvonallal és munkakönyvtárral (`WorkingDirectory`).
- **Helyi mappák, külső alkalmazások és URL linkek:** Natív Windows fájl- és mappatallózó az **Új gomb / Szerkesztés** ablakban, `http://`/`https://` URL-validáció és jól látható toast hibaértesítések.
- **Gyorsműveleti sáv & rendezés:** *„Minden eszköz indítása”* a kijelölt alap eszközökhöz, drag-and-drop átrendezés szekción belül és szekciók között, valamint jobb klikk / `⋮` gyorsmenü (*Szerkesztés*, *Sorrend módosítása*, *Útvonal/URL másolása*, *Törlés*).
- **Modding Jegyzet & TODO panel:** Összecsukható jobb oldalsáv teendőlistával (felvétel, pipálás, dupla kattintásos szerkesztés, törlés, *Kész teendők törlése*) és automatikusan mentett több soros gyorsjegyzettel (`Ctrl+S` azonnali mentéshez).

## Újrafordítás (fejlesztőknek)

A `build_exe.bat` futtatásával (vagy az alábbi paranccsal) bármikor újrafordítható az egyfájlos `.exe`:

```bat
dotnet publish BG3ModdingDashboard.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```
