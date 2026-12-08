namespace OmniPad.Core.Ai;

public static class AiPromptTemplates
{
    public const string FormatInstructionPrompt = """
Piš dokument ve formátu OmniPad (.opad) – čistý UTF-8 GitHub Flavored Markdown s těmito přesnými pravidly:
- Nadpisy: `#` až `####`
- Inline formátování: `**tučné**`, `*kurzíva*`, `~~přeškrtnuté~~`, `` `kód` ``, `[text](url)`, podtržení `<u>text</u>`
- Zvýrazňovač: `<mark>text</mark>` (žlutá) nebo `<mark data-color="BARVA">text</mark>`
- Barva textu: `<span data-color="BARVA">text</span>`
- Povolené hodnoty BARVA: `yellow`, `green`, `blue`, `red`, `purple`, `orange`, `pink`, `gray`
- Úkoly: `- [ ] úkol` a `- [x] hotovo`, seznamy: `- položka` / `1. položka`, oddělovač: `---`
- Bloky kódu: ```jazyk ... ```, tabulky: standardní GFM tabulka
- Zvýrazněné rámečky (Callouty / GitHub Alerts):
  > [!TIP] Volitelný nadpis
  > Obsah rámečku.
  (typy: `NOTE`, `TIP`, `WARNING`, `IMPORTANT`, `CAUTION`)
- Nepoužívej jiné HTML tagy ani vlastní CSS styly.
- Vrať rovnou obsah dokumentu připravený k vložení (Ctrl+V) do OmniPadu nebo k uložení jako soubor `.opad`.
""";

    public static string BuildEditDocumentPrompt(string currentOpadSource) =>
        $"""
{FormatInstructionPrompt}

---
Uprav následující OmniPad dokument podle mého dalšího zadání a vrať celý výsledný dokument ve stejném formátu `.opad`:

```markdown
{currentOpadSource.TrimEnd()}
```
""";

    public const string WelcomeDemoDocument = """
---
omnipad: 1
title: Rychlý tahák – Vítej v OmniPadu
tags: [tahák, průvodce]
---

# Příprava na HR screening (Ukázkový tahák)

> [!TIP] Rychlé ovládání při hovoru
> Klikni vpravo nahoře na **👁 Čtecí režim** (`Ctrl+Shift+R`) pro zamknutí proti nechtěnému přepsání a na **📌 Navrch** (`Ctrl+Shift+T`) pro připnutí okna nad videohovor. Levou osnovu přepneš přes `Ctrl+Shift+O`.

## Klíčové body k sobě

- **Představení (30 s):** <mark>Senior .NET / C# vývojář</mark> se zaměřením na výkon, čistou architekturu a desktopové i backendové aplikace.
- **Platová představa:** <mark data-color="green">95–115 tis. Kč / MD dle rozsahu</mark>, nástup možný dohodou.
- **Preferovaný režim:** Hybrid / Remote, flexibilní pracovní doba.

## Kontrolní seznam před hovorem

- [x] Otevřít tento tahák jedním klikem bez čekání na aktualizace
- [x] Připnout záložku pravým klikem (nejde pak omylem zavřít)
- [ ] Zkontrolovat jméno recruiterky a název pozice
- [ ] Zeptat se na technický stack a složení týmu

## Srovnání priorit

| Oblast | Co chci | Poznámka |
| :--- | :--- | :--- |
| Projekt | Dlouhodobý produkt | <mark data-color="blue">Moderní .NET 9/10</mark> |
| Tým | Samostatnost a code review | Přímá domluva bez zbytečné byrokracie |
| Benefity | Home office, vzdělávání | <span data-color="green">Důležitá stabilita</span> |

## Spolupráce s AI a rychlé zkratky

> [!NOTE] Jak vložit dokument z AI (ChatGPT, Claude, Gemini)
> Stačí zkopírovat odpověď AI a stisknout `Ctrl+V` – OmniPad automaticky převede Markdown i HTML na čistě naformátovaný dokument. V liště pod tlačítkem **AI** najdeš hotové instrukce, díky kterým ti AI vygeneruje dokument včetně zvýrazňovačů a rámečků.

```csharp
// Psaní na začátku řádku automaticky formátuje:
// #  -> Nadpis 1    |  -   -> Odrážka     |  []  -> Checkbox
// >  -> Citace      |  --- -> Oddělovač   |  ``` -> Blok kódu
Console.WriteLine("OmniPad je připraven.");
```

---

Vyzkoušej **tučné** (`Ctrl+B`), *kurzívu* (`Ctrl+I`), <u>podtržení</u> (`Ctrl+U`), ~~přeškrtnutí~~ (`Ctrl+Shift+X`), <mark>žlutý</mark> i <mark data-color="red">červený zvýrazňovač</mark> (`Ctrl+Shift+H`) nebo `Ctrl+P` pro bleskové přepínání taháků.
""";
}
