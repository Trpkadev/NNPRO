# Uživatelská příručka — E-Learning

Vítejte v uživatelské příručce webové vzdělávací platformy **E-Learning**. Tento dokument popisuje všechny dostupné
funkce aplikace z pohledu studentů, lektorů i správců.

---

## Obsah

1. [Přehled aplikace a uživatelských rolí](#1-přehled-aplikace-a-uživatelských-rolí)
2. [Registrace, přihlášení a odhlášení](#2-registrace-přihlášení-a-odhlášení)
3. [Orientace v rozhraní](#3-orientace-v-rozhraní)
4. [Můj profil a nastavení účtu](#4-můj-profil-a-nastavení-účtu)
5. [Průvodce pro studenty](#5-průvodce-pro-studenty)
6. [Průvodce pro lektory (Lektorská zóna)](#6-průvodce-pro-lektory-lektorská-zóna)
7. [Průvodce pro správce (Administrace)](#7-průvodce-pro-správce-administrace)
8. [Časté dotazy a řešení problémů](#8-časté-dotazy-a-řešení-problémů)

---

## 1. Přehled aplikace a uživatelských rolí

Platforma **E-Learning** slouží k tvorbě, správě a studiu online kurzů složených z tematických sekcí, výukových lekcí
(text, video, soubory ke stažení) a hodnotících kvízů.

Aplikace rozlišuje tři uživatelské role:

| Funkce                                             | Student |           Lektor            | Správce |
|----------------------------------------------------|:-------:|:---------------------------:|:-------:|
| Prohlížení katalogu kurzů                          |   Ano   |             Ano             |   Ano   |
| Zápis a odhlášení ze studijních kurzů              |   Ano   |              —              |    —    |
| Studium lekcí, sledování postupu, stahování příloh |   Ano   |    Ano *(u svých kurzů)*    |   Ano   |
| Spouštění a odevzdávání kvízů                      |   Ano   | Ano *(u přístupných kurzů)* |   Ano   |
| Vytváření a úprava kurzů, sekcí, lekcí a kvízů     |    —    |             Ano             |   Ano   |
| Správa zapsaných studentů a lektorů kurzu          |    —    |             Ano             |   Ano   |
| Zobrazení pokusů studentů v kvízech                |    —    |             Ano             |   Ano   |
| Správa uživatelů, změna rolí a ukončování relací   |    —    |              —              |   Ano   |

> **Tip:** Aplikace funguje jako PWA (Progressive Web App) a plně se přizpůsobuje obrazovkám počítačů, tabletů i
> mobilních telefonů.

---

## 2. Registrace, přihlášení a odhlášení

Pro vstup do aplikace je nutné být přihlášený. Pokud nepřihlášený uživatel otevře chráněnou stránku (např. odkaz na
konkrétní kurz), bude přesměrován na přihlášení a po úspěšném přihlášení se automaticky vrátí na původní stránku.

### 2.1 Registrace nového účtu

1. Na přihlašovací obrazovce klikněte na **Zaregistrujte se** (nebo přejděte na `/register`).
2. Vyplňte formulář:
    - **Uživatelské jméno** — minimálně 3 znaky, nesmí obsahovat znak `@`.
    - **E-mailová adresa** — platný formát e-mailu.
    - **Heslo** — minimálně 8 znaků. Pod polem se průběžně zobrazuje indikátor síly hesla (pro vyšší bezpečnost
      doporučujeme alespoň 12 znaků).
    - **Potvrzení hesla** — musí se shodovat se zadaným heslem.
3. Klikněte na **Zaregistrovat se**. Po úspěšné registraci budete přihlášeni a přesměrováni na hlavní přehled.

Nově registrovaný účet získává roli **Student**.

### 2.2 Přihlášení

1. Otevřete stránku `/login`.
2. Do pole **E-mail nebo uživatelské jméno** zadejte buď své uživatelské jméno, nebo e-mailovou adresu.
3. Zadejte **Heslo** (pomocí ikony oka lze zobrazit zadaný text).
4. Klikněte na **Přihlásit se**.

### 2.3 Odhlášení

- **Na počítači:** klikněte na ikonu odhlášení v pravé části horní lišty vedle svého uživatelského jména.
- **Na mobilu:** otevřete boční menu ikonou vlevo nahoře a klikněte na tlačítko **Odhlásit se**.

---

## 3. Orientace v rozhraní

### Horní navigační lišta

- **Logo E-Learning** — návrat na hlavní stránku (**Přehled a katalog**).
- **Hlavní odkazy** (zobrazují se podle vaší role):
    - **Přehled a katalog** (`/`) — úvodní přehled, zapsané kurzy a katalog všech kurzů.
    - **Lektorská zóna** (`/instructor`) — dostupné pro role *Lektor* a *Správce*.
    - **Administrace** (`/admin`) — dostupné pouze pro roli *Správce*.
- **Přepínač jazyka (`CS` / `EN`)** — okamžitě přepíná rozhraní mezi češtinou a angličtinou. Volba se ukládá v
  prohlížeči.
- **Přepínač světlého / tmavého režimu** — ikona měsíce/slunce v pravé části lišty.
- **Profil uživatele** — kliknutím na své jméno a štítek role přejdete do sekce **Můj profil**.

Na menších displejích jsou navigační odkazy, profil a odhlášení dostupné přes **mobilní vysouvací menu** (ikona tří čar
vlevo nahoře).

---

## 4. Můj profil a nastavení účtu

Stránku otevřete kliknutím na své jméno v horní liště nebo na tlačítko **Můj profil** na úvodní stránce (`/profile`).

### 4.1 Přehled podle role

- **Student:** zobrazí celkový počet zapsaných kurzů, počet dokončených lekcí na aktuální stránce a stránkovaný seznam
  kurzů s procentuálním postupem a názvem další doporučené lekce. Kliknutím na kurz otevřete jeho detail.
- **Lektor:** zobrazí počet spravovaných kurzů, rychlý vstup do **Lektorské zóny** a seznam vlastních spravovaných kurzů
  s přímým odkazem do editoru kurzu.
- **Správce:** zobrazí rychlé karty pro přechod do **Administrace** a **Lektorské zóny**.

### 4.2 Úprava přihlašovacích údajů

V kartě **Nastavení účtu** můžete změnit:

1. **Uživatelské jméno** (min. 3 znaky, bez znaku `@`).
2. **E-mailovou adresu**.
3. **Současné heslo** (povinné pro potvrzení změn, min. 8 znaků).
4. **Nové heslo** (volitelné — ponechte prázdné, pokud heslo nechcete měnit; jinak min. 8 znaků).

Kliknutím na **Uložit změny profilu** se změny projeví. Z bezpečnostních důvodů budete následně přesměrováni na
přihlašovací stránku a je nutné se **znovu přihlásit**.

### 4.3 Smazání účtu (Nebezpečná zóna)

Pod formulářem nastavení účtu rozbalte sekci **Nebezpečná zóna** a klikněte na **Smazat můj účet**. Po potvrzení v
dialogu bude účet včetně studijních dat trvale odstraněn.

> **Pozor:** Účet nelze smazat, pokud vlastní nahrané soubory nebo jde o posledního správce systému.

---

## 5. Průvodce pro studenty

### 5.1 Hlavní přehled a katalog kurzů

Na hlavní stránce (`/`) najdete:

1. **Uvítací přehledový banner** — souhrn vašich zapsaných kurzů a celkového počtu dokončených lekcí.
2. **Moje kurzy** — přehled kurzů, ve kterých jste zapsaní, se stavem dokončených lekcí. Tlačítko **Pokračovat ve
   studiu** vás přenese rovnou na další nedokončenou lekci (nebo na detail kurzu, pokud už jsou všechny dokončené).
3. **Katalog kurzů** — seznam všech dostupných kurzů v systému:
    - **Vyhledávání:** zadejte část názvu kurzu do vyhledávacího pole.
    - **Řazení:** přepínejte mezi řazením podle **Nejnovější / ID** nebo **Název kurzu** a mezi vzestupným/sestupným
      směrem. Tlačítkem **Vymazat filtry** obnovíte výchozí zobrazení.
    - **Načítání dalších kurzů:** při posunu dolů se kurzy načítají automaticky, případně klikněte na **Načíst další**.
    - Každá karta kurzu zobrazuje štítek **Veřejný kurz** nebo **Vyžaduje přístupový klíč** a případně odznak
      **Zapsáno**.

### 5.2 Zápis do kurzu a odhlášení z kurzu

- **Zápis:** u nezapsaného kurzu klikněte na **Zapsat se do kurzu** (v katalogu nebo na detailu kurzu).
    - U **veřejného kurzu** stačí zápis potvrdit tlačítkem **Zapsat se do kurzu**.
    - U **kurzu s přístupovým klíčem** zadejte přístupový klíč poskytnutý lektorem a potvrďte.
    - Po úspěšném zápisu z katalogu se automaticky otevře detail kurzu.
- **Odhlášení:** na detailu kurzu klikněte na **Odhlásit se z kurzu** a potvrďte volbu v dialogu.

### 5.3 Detail kurzu a osnova

Na stránce detailu kurzu (`/courses/:id`) naleznete:

- Název, popis a seznam přiřazených lektorů.
- **Celkový průchod kurzem** — ukazatel pokroku v procentech a poměr dokončených lekcí.
- **Obsah kurzu a tematické sekce** — jednotlivé sekce lze rozbalovat a sbalovat kliknutím na jejich hlavičku. První
  sekce je po otevření automaticky rozbalená.
    - **Lekce** zobrazují pořadí, název, štítek **Video** (pokud lekce obsahuje video) a odznak **Dokončeno**.
    - **Kvízy** zobrazují název, minimální hranici úspěšnosti v procentech a případný maximální počet pokusů.
- Tlačítko **Obnovit** v pravém horním rohu znovu načte aktuální data kurzu.

### 5.4 Studium lekcí

Po kliknutí na lekci (`/courses/:courseId/lessons/:lessonId`) se otevře její detail:

- **Označení postupu:** tlačítkem **Označit lekci jako dokončenou** (případně **Zrušit označení dokončení**) si sami
  evidujete splnění lekce. Stav se okamžitě promítne do celkového postupu kurzu.
- **Výukové video:** pokud má lekce přiřazené video, zobrazí se vestavěný přehrávač s ovládacími prvky.
- **Obsah lekce:** formátovaný textový studijní materiál.
- **Studijní materiály a přílohy ke stažení:** seznam přiložených souborů s typem a velikostí. Kliknutím na tlačítko
  **Stáhnout** soubor uložíte do svého zařízení.
- **Navigace:** ve spodní části stránky můžete přejít přímo na **Předchozí lekci** nebo **Další lekci**, případně se v
  horní liště vrátit tlačítkem **Zpět na detail kurzu**.

### 5.5 Absolvování kvízů

Po kliknutí na kvíz (`/courses/:courseId/quizzes/:quizId`) uvidíte jeho přehled:

- **Parametry kvízu:** hranice úspěšnosti (%), limit pokusů (nebo *Neomezený počet pokusů*) a časový limit (nebo *Bez
  časového limitu*).
- **Spustit pokus o kvíz:** zahájí nový pokus (tlačítko je neaktivní, pokud jste vyčerpali maximální povolený počet
  pokusů).

#### Průběh pokusu

- V horní pevné liště vidíte název kvízu, číslo pokusu, požadovanou hranici úspěšnosti, **zbývající čas** (pokud je
  nastaven limit — v posledních 30 sekundách se zvýrazní červeně) a tlačítko **Odevzdat a vyhodnotit kvíz**.
- Otázky mohou být tří typů:
    - **Jedna správná odpověď** — vyberte právě jednu možnost.
    - **Více správných odpovědí** — lze zaškrtnout libovolný počet možností.
    - **Pravda / Nepravda** — volba mezi Ano / Ne.
- Otázky i jednotlivé odpovědi mohou obsahovat doplňující obrázek.
- **Průběžné ukládání:** vybrané odpovědi se průběžně ukládají v prohlížeči. Pokud pokus opustíte bez odevzdání, můžete
  se k němu vrátit v tabulce **Moje historie pokusů** kliknutím na **Pokračovat**.
- **Automatické odevzdání:** po vypršení časového limitu se kvíz automaticky odešle a vyhodnotí.

#### Vyhodnocení a historie pokusů

- Po odevzdání se zobrazí celkové procentuální skóre, výsledek (**Splněno** / **Nesplněno**) a přehled jednotlivých
  otázek se získanými body a vašimi zvolenými odpověďmi.
- V tabulce **Moje historie pokusů** si můžete kdykoli otevřít výsledek libovolného dřívějšího pokusu kliknutím na
  **Zobrazit detail**.

---

## 6. Průvodce pro lektory (Lektorská zóna)

Do lektorské zóny vstoupíte přes odkaz **Lektorská zóna** v horní navigaci (`/instructor`). Správci mají přístup do
lektorské zóny ke všem kurzům, lektoři ke svým přiřazeným kurzům.

### 6.1 Správa seznamu kurzů

Na úvodní stránce lektorské zóny můžete:

- **Vyhledávat a řadit** své kurzy (podle ID nebo názvu, vzestupně/sestupně).
- **Vytvořit nový kurz** tlačítkem **Nový kurz** — zadejte název kurzu, popis a volitelně **přístupový klíč** (ponechte
  prázdné pro veřejný kurz). Po vytvoření se rovnou otevře editor kurzu.
- **Spravovat obsah a studenty** — otevře editor konkrétního kurzu.
- **Upravit kurz** (ikona tužky) — změní název, popis nebo přístupový klíč.
- **Smazat kurz** (ikona koše) — odstraní kurz po potvrzení.

> **Poznámka:** Kurz, sekci ani kvíz nelze smazat, pokud studenti již odevzdali pokusy o kvíz.

### 6.2 Editor kurzu (`/instructor/courses/:id`)

V horní liště editoru se můžete vrátit zpět na přehled, ručně obnovit data, zobrazit studentský náhled (**Otevřít
kurz**) nebo upravit základní údaje kurzu (**Upravit kurz**).

Editor je rozdělen do tří záložek:

#### Záložka 1: Struktura a obsah kurzu

1. **Sekce:**
    - Kliknutím na **Přidat sekci** vytvoříte novou tematickou sekci (název + pořadí).
    - Každý panel sekce umožňuje sekci upravit (tužka), smazat (koš) nebo do ní přidat lekci či kvíz.
2. **Lekce:**
    - Klikněte na **Přidat lekci** (nebo ikonu tužky u existující lekce).
    - Vyplňte **Název lekce**, **Pořadí lekce** (1–65535), volitelně nahrajte **Video soubor** (existující video lze
      odebrat tlačítkem *Odebrat video*) a napište **Obsah lekce** pomocí vestavěného formátovacího HTML editoru
      (nadpisy, tučné/kurzíva/podtržení, odrážkové i číslované seznamy, odkazy, odebrání formátování).
    - **Přílohy:** tlačítkem **Přílohy** na řádku lekce otevřete dialog pro nahrání nových souborů ke stažení, jejich
      stažení nebo smazání.
3. **Kvízy:**
    - Klikněte na **Přidat kvíz** (nebo ikonu tužky u existujícího kvízu).
    - Nastavte:
        - **Název kvízu**
        - **Hranice úspěšnosti (%)** — číslo od `0` do `100` (výchozí `75`)
        - **Max. počet pokusů** — číslo od `1` do `100`, nebo prázdné pro neomezený počet
        - **Časový limit** — hodiny (`0–24`), minuty (`0–59`), sekundy (`0–59`); celkový limit max. 24 hodin; prázdná
          všechna pole = bez limitu
        - **Náhodné pořadí otázek** / **Náhodné pořadí odpovědí**
4. **Otázky a odpovědi kvízu:**
    - Tlačítkem **Otázky a odpovědi** otevřete editor otázek.
    - Přidejte nebo upravte otázku: text, typ (*Jedna správná odpověď*, *Více správných odpovědí*, *Pravda / Nepravda*),
      bodovou hodnotu (`1–100`) a volitelný obrázek.
    - Pod každou otázkou spravujete **Možnosti odpovědí**:
        - U otázek *Jedna správná odpověď* a *Více správných odpovědí* přidáváte textové odpovědi (případně s obrázkem)
          a tlačítkem **Správná** označujete správnou/správné odpovědi. U *Jedna správná odpověď* se označením nové
          možnosti ostatní automaticky odznačí.
        - U typu *Pravda / Nepravda* klikněte na **Vytvořit odpovědi Ano / Ne** a poté označte, která z dvojice je
          správná.
    - **Důležité:** jakmile studenti mají v kvízu aktivní nebo odevzdané pokusy, kvíz a jeho otázky/odpovědi jsou
      uzamčeny proti úpravám.
5. **Pokusy studentů:**
    - Tlačítkem **Pokusy studentů** zobrazíte stránkovanou tabulku všech pokusů v daném kvízu (jméno a e-mail studenta,
      čas zahájení a odevzdání, procentuální skóre, výsledek *Splněno* / *Nesplněno*).

#### Záložka 2: Studenti

- **Ruční zápis studenta:** začněte psát uživatelské jméno nebo e-mail studenta — od 2 znaků se zobrazí našeptávač s
  nalezenými studenty. Kliknutím na návrh nebo odesláním přesného údaje a kliknutím na **Zapsat studenta** studenta
  zapíšete bez potřeby přístupového klíče.
- **Seznam zapsaných studentů:** zobrazuje jméno, e-mail, datum zápisu a studijní postup (dokončené lekce a procenta).
  Ikonou koše lze studenta z kurzu odebrat.

#### Záložka 3: Lektoři

- **Přidání lektora:** zadejte přesné uživatelské jméno nebo e-mail uživatele s rolí *Lektor* nebo *Správce* a klikněte
  na **Přidat lektora**.
- **Přiřazení lektoři:** přehled lektorů kurzu s možností obnovení seznamu a odebrání lektora ikonou koše.

---

## 7. Průvodce pro správce (Administrace)

Do administrace vstoupíte přes odkaz **Administrace** v horní navigaci (`/admin`).

### 7.1 Přehled a filtrování uživatelů

- **Filtry:** tabulku uživatelů lze filtrovat podle **uživatelského jména**, **e-mailu** a **role** (*Všechny role*,
  *Správce*, *Lektor*, *Student*). Tlačítkem **Vymazat filtry** všechny filtry zrušíte.
- **Správa kurzů:** tlačítko v pravé části filtrační lišty vás přepne přímo do lektorské zóny.
- **Tabulka uživatelů:** zobrazuje ID, uživatelské jméno, e-mail, barevně odlišenou roli, počet zapsaných kurzů, počet
  aktivních relací a akce (**Upravit** a **Smazat**).

### 7.2 Detail uživatele, změna role a správa relací

Kliknutím na **Upravit** u vybraného uživatele se otevře postranní panel s těmito částmi:

1. **Statistiky uživatele:** zapsané kurzy, záznamy postupu lekcí, počet pokusů o kvízy a počet aktivních relací.
2. **Změna role uživatele:** vyberte novou roli (*Student*, *Lektor*, *Správce*) a klikněte na **Uložit**.
    - Po změně role jsou uživateli automaticky ukončeny všechny aktivní relace, aby se nová oprávnění ihned projevila.
    - Poslednímu správci v systému nelze odebrat roli správce.
3. **Upravit údaje uživatele:** změna uživatelského jména, e-mailu a volitelně nastavení nového hesla (min. 8 znaků).
4. **Zapsané kurzy:** přehled kurzů, ve kterých je uživatel zapsán, včetně procentuálního postupu.
5. **Aktivní relace:** přehled přihlášených zařízení s IP adresou a dobou vypršení.
    - Tlačítkem **Ukončit relaci** odhlásíte konkrétní zařízení.
    - Tlačítkem **Odhlásit ze všech zařízení** ukončíte všechny relace uživatele najednou.

### 7.3 Smazání uživatele

Klikněte na ikonu koše v řádku uživatele a potvrďte smazání. Posledního správce systému nelze smazat.

---

## 8. Časté dotazy a řešení problémů

- **Nevidím lekce a kvízy v kurzu (zobrazuje se „Obsah kurzu je uzamčený“).**
  Nejste v kurzu zapsaní. Klikněte na **Zapsat se do kurzu** (u uzavřených kurzů zadejte přístupový klíč od lektora).
- **Po uložení změn v profilu mě aplikace odhlásila.**
  Jde o standardní bezpečnostní chování při změně přihlašovacích údajů. Přihlaste se prosím znovu s aktualizovanými
  údaji.
- **Nemohu spustit další pokus o kvíz.**
  Zkontrolujte limit počtu pokusů na kartě kvízu. Pokud jste dosáhli maxima, další pokus již nelze zahájit.
- **Jako lektor nemohu upravit nebo smazat kvíz / otázku.**
  Kvíz již obsahuje aktivní nebo odevzdané pokusy studentů. Z důvodu zachování integrity výsledků jsou jeho úpravy a
  smazání blokovány.
- **Zobrazila se stránka „Přístup odepřen“ (403).**
  Váš účet nemá potřebnou roli pro přístup do této sekce (např. *Student* se pokouší otevřít *Lektorskou zónu* nebo
  *Administraci*).
- **Nemohu smazat vlastní účet.**
  Účet nelze smazat, pokud jste posledním správcem systému nebo vlastníte nahrané soubory (videa, obrázky, přílohy)
  používané v kurzech.