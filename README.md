# OmniPad

Ultra-rychlý, lehký desktopový editor formátovaných poznámek a dokumentů pro Windows postavený na **.NET 10 (WPF)** bez externích závislostí.

OmniPad řeší mezeru mezi pomalým kancelářským balíkem a nečitelným Poznámkovým blokem: spouští se za zlomek sekundy, neruší vyskakovacími aktualizacemi, nabízí intuitivní vizuální formátování a ukládá data v plně přenositelném textovém formátu `.opad`, který bezchybně ovládá i každá AI.

![Ukázka editoru OmniPad](docs/omnipad-preview.png)

---

## Hlavní vlastnosti

- **Bleskový start a minimální velikost:** Framework-dependent single-file `OmniPad.exe` pro `win-x64` má přibližně **500 KB** a nulové externí balíčky.
- **Okamžitý přístup k tahákům a poznámkám:**
  - **Připnuté záložky** (`📌`) vlevo – nejdou omylem zavřít a automaticky se obnovují při dalším spuštění.
  - **Rychlý přepínač (`Ctrl+P`)** – okamžité filtrování otevřených i nedávných dokumentů podle názvu nebo nadpisů.
  - **Čtecí / Call režim (`Ctrl+Shift+R`)** – skryje formátovací lištu a zamkne text proti nechtěnému přepsání během hovoru, přičemž klikací checkboxy, osnova a hledání zůstávají aktivní.
  - **Připnout okno navrch (`Ctrl+Shift+T`)** – Always-on-Top nad videohovorem (Teams, Meet, Zoom).
  - **Živá osnova nadpisů (`Ctrl+Shift+O`)** – klikací seznam sekcí v levém panelu pro okamžitý skok v dokumentu.
- **Rychlé vizuální formátování (WYSIWYG):**
  - Nadpisy (`H1–H3`), tučné, kurzíva, podtržené, přeškrtnuté, inline kód, **5 sémantických zvýrazňovačů** (poslední barva na jeden klik / `Ctrl+Shift+H`), barvy textu.
  - Odrážkové a číslované seznamy, interaktivní **úkoly / checkboxy**, **zvýrazněné rámečky (Callout boxy)** (*Info, Tip, Pozor, Důležité*), citace, bloky kódu, tabulky, oddělovače a odkazy (`Ctrl+K`).
  - Chytré psaní na začátku řádku (`# `, `- `, `1. `, `[] `, `> `, `! `, `---`, ```` ``` ````).
  - Tmavý (výchozí) a světlý motiv včetně nativního barevného titulkového pruhu Windows 10/11.
- **Nativní spolupráce s AI (ChatGPT, Claude, Gemini, AI agenti):**
  - **Smart Paste (`Ctrl+V`):** Vložený Markdown nebo HTML ze schránky se okamžitě převede do čistých nativních bloků OmniPadu bez webového balastu (s možností 1-klik návratu na prostý text).
  - **Menu `✦ AI`:** Zkopírování kompaktních instrukcí pro AI, zkopírování aktuálního dokumentu pro AI úpravu i kopírování čistého Markdownu (`Ctrl+Shift+C`).
  - **Auto-Reload (`FileSystemWatcher`):** Pokud AI agent nebo externí nástroj upraví otevřený `.opad` soubor na disku, OmniPad jej plynule přenačte (a při neuložených změnách nabídne bezpečný výběr).
- **Přenositelnost a integrace do Windows:**
  - Asociace přípony `.opad` (a volitelně `.md`) v Nastavení bez nutnosti administrátorských práv (`HKCU`).
  - Jediná běžící instance (dvojklik v Průzkumníku otevře soubor jako novou záložku).
  - Export do samostatného stylovaného **HTML5** (s Dark/Light a tiskovými styly), čistého **Markdownu (.md)** i přímý **Tisk**.

---

## Formát souboru `.opad`

Soubory **`.opad`** (*OmniPad Document*) jsou čisté **UTF-8 textové soubory** založené na GitHub Flavored Markdownu s bezpečnou podmnožinou inline micro-HTML značek pro prvky, které běžný Markdown neumí (`<u>`, `<mark>`, `<mark data-color="...">`, `<span data-color="...">`) a volitelnou hlavičkou metadat.

Díky tomu jsou soubory `.opad`:
1. **100 % přenositelné** – čitelné v libovolném textovém editoru, na GitHubu i v verzování Git.
2. **Bezpečně oddělené vlastní příponou** – ve Windows je lze asociovat přímo s OmniPadem, aniž by se přepsalo nastavení `.md` pro vývojářské editory.
3. **Přirozené pro AI** – jakýkoliv jazykový model dokáže bezchybně vytvořit formátovaný `.opad` dokument.

Ukázkové dokumenty najdeš ve složce `examples/`:
- [`examples/ukazkovy-dokument.opad`](examples/ukazkovy-dokument.opad) – ukázkový textový dokument se všemi formátovacími prvky (zobrazený na náhledu výše)
- [`examples/hr-screening-tahak.opad`](examples/hr-screening-tahak.opad) – ukázka rychlého taháku pro telefonát

---

## Klávesové zkratky

| Zkratka | Akce | Zkratka | Akce |
| :--- | :--- | :--- | :--- |
| `Ctrl+N` / `Ctrl+W` | Nová poznámka / Zavřít záložku | `Ctrl+B` / `Ctrl+I` / `Ctrl+U` | Tučné / Kurzíva / Podtržené |
| `Ctrl+O` / `Ctrl+S` | Otevřít / Uložit | `Ctrl+Shift+X` / `Ctrl+E` | Přeškrtnuté / Inline kód |
| `Ctrl+P` | **Rychlý přepínač dokumentů** | `Ctrl+Shift+H` | Zvýrazňovač (poslední barva) |
| `Ctrl+F` | **Hledat v dokumentu** | `Ctrl+Alt+1..3` / `0` | Nadpis 1–3 / Normální text |
| `Ctrl+Shift+R` | **Čtecí / Call režim** | `Ctrl+Shift+8` / `7` / `9` | Odrážky / Číslování / Checkbox |
| `Ctrl+Shift+T` | **Připnout okno navrch** | `Ctrl+Enter` | Odškrtnout úkol / Vyskočit z bloku |
| `Ctrl+Shift+O` | Panel Osnovy nadpisů | `Ctrl+K` / `Ctrl+\` | Vložit odkaz / Vyčistit formát |
| `Ctrl+Shift+M` | Přepnout zdrojový kód `.opad` | `Ctrl+Shift+V` / `Ctrl+Shift+C` | Vložit prostý text / Kopírovat Markdown |

---

## CLI a automatizace

```powershell
# Otevření souboru (v již běžící instanci otevře novou záložku)
OmniPad.exe cesta\k\poznamkam.opad

# Otevření výstupu z jiného nástroje nebo AI přes pipe
Get-Content vystup.md -Raw | OmniPad.exe --stdin

# Headless export do samostatného HTML (bez otevření okna)
OmniPad.exe --export-html examples\hr-screening-tahak.opad tahak.html
```

---

## Požadavky a sestavení

- Windows 10 / 11 (x64)
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (pro běh publikovaného `OmniPad.exe`)
- .NET 10 SDK (pro sestavení ze zdrojových kódů)

```powershell
# Spuštění unit testů jádra (parser, serializer, Smart Paste, export)
dotnet run --project tests/OmniPad.Tests/OmniPad.Tests.csproj -c Release

# Vytvoření malého jednosouborového win-x64 release (~500 KB)
dotnet publish src/OmniPad/OmniPad.csproj -c Release -r win-x64 --self-contained false -o publish/win-x64
```

Nebo jednoduše spusť přiložený skript:

```powershell
.\build.ps1
```

## Struktura projektu

- `src/OmniPad.Core` – přenositelné jádro bez WPF a bez externích závislostí (AST model, `.opad` parser & kanonický serializer, `HtmlFragmentParser`, `MarkdownHeuristics`, `StandaloneHtmlExporter`, AI šablony).
- `src/OmniPad` – nativní WPF desktopová aplikace pro Windows (`net10.0-windows`).
- `tests/OmniPad.Tests` – automatizované testy bezztrátového round-tripu, AI tolerance a Smart Paste.
- `examples/` – ukázkový `.opad` dokument.
