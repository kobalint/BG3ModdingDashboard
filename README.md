# Baldur's Gate 3 Modding Dashboard (Single EXE)

Natív Windows asztali (WPF / .NET 8) egyfájlos alkalmazás Baldur's Gate 3 moddoláshoz — sötét RPG-ihletésű felülettel, nagy kártya-gombokkal és kompakt négyzetrács nézettel.

## Indítás

Kattints duplán a `BG3ModdingDashboard.exe` fájlra.
- Nincs szükség böngészőre vagy külön Python/web szerverre.
- Első indításkor az `.exe` mellé automatikusan létrejön a `dashboard_config.json` fájl az előre feltöltött magyar alapbeállításokkal.
- A `.exe` mellé mentett `dashboard_config.json` minden módosítást automatikusan megőriz.

## Fő funkciók

- **Drag & Drop hozzáadás:** Húzz közvetlenül az ablakba (vagy bármelyik szekcióra) mappákat, `.exe` programokat, `.lnk` / `.url` parancsikonokat, egyéb fájlokat vagy böngészőből URL linkeket — azonnal gombként adja hozzá őket.
- **Eredeti és témázott alkalmazás-ikonok:** Használhatod a programok valódi Windows ikonját (`Eredeti app`), azok a kártya kiemelő színére átszínezett változatát (`Témázott app`), vagy a beépített vektoros RPG ikonokat (`Vektoros`), kártyánként és a felső **Ikonok** gombbal globálisan is váltva.
- **Kompakt nézet (`Ctrl+M`):** Egy kattintással kisebb, négyzetes ikon-csempékre váltható a felület, így kisebb méretű ablakban is sok gomb elfér egymás mellett.
- **Baldur's Gate 3 Split gomb:** Két 50%–50% arányban osztott, külön kattintható fél (*Vulkan / Main* és *DX11*) saját `.exe` útvonallal és munkakönyvtárral (`WorkingDirectory`).
- **Gyorsműveleti sáv & rendezés:** *„Minden eszköz indítása”* a kijelölt alap eszközökhöz, `Ctrl+K` keresés, drag-and-drop átrendezés szekción belül és szekciók között, valamint jobb klikk / `⋮` gyorsmenü.
- **Modding Jegyzet & TODO panel:** Összecsukható jobb oldalsáv teendőlistával és automatikusan mentett több soros gyorsjegyzettel (`Ctrl+S` azonnali mentéshez).

## Újrafordítás (fejlesztőknek)

A `build_exe.bat` futtatásával (vagy az alábbi paranccsal) bármikor újrafordítható az egyfájlos `.exe`:

```bat
dotnet publish BG3ModdingDashboard.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```
