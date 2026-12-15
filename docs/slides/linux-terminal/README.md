# Knuds nattevagt i Linux-terminalen

**20 minutter · to og to** · [Prøv Knuds terminal i LUP](https://lup.dk/slides/linux-terminal/#terminal)

»NOOT NOOT! Måleren under isen viser næsten kogende vand. Kan I finde det præcise tidspunkt og se, hvad der skete minuttet efter?«

Én taster. Makkeren forudsiger, hvilken mappe I står i efter hver kommando. Byt roller efter trin 2. Aflevér målingen, et tidsstempel og to forskellige veje til filen.

## 1. Gør terminalen klar · 4 min.

Prøv først at gå ind i `igloo`, læse `temperature.csv` og gå hjem igen i LUP. I simulationen er I logget ind som Knud, så `cd ~` fører til `/home/knud`.

Åbn nu Bash på Ubuntu eller Debian. Kopiér hele blokken én gang. [`mktemp -d`](https://gnu.org/software/coreutils/manual/coreutils.pdf#page=188) opretter en ny, tom mappe til jeres filer. Bliv i samme terminal, så Bash husker variablen `$knud`.

```bash
demo=$(mktemp -d /tmp/knud.XXXXXXXX) &&
knud="$demo/home/knud" &&
mkdir -p "$knud/igloo" "$knud/notes" "$knud/.config" &&
printf '%s\n' \
  '2026-01-08T09:13:00Z,21' \
  '2026-01-08T09:14:00Z,99' \
  '2026-01-08T09:15:00Z,22' > "$knud/igloo/temperature.csv" &&
chmod 600 "$knud/igloo/temperature.csv" &&
printf '%s\n' '09:14:00Z start' '09:14:01Z saved' > "$knud/igloo/service.log" &&
printf '%s\n' 'Check the sensor at 09:14 UTC.' > "$knud/notes/Night shift.txt" &&
cd "$knud" &&
pwd
```

Stien skal begynde med `/tmp/knud.` og slutte på `/home/knud`. **Brug `cd "$knud"` til at finde tilbage til øvelsen.** Her fører `cd ~` til jeres egen hjemmemappe.

## 2. Tegn et kort · 4 min.

Kør linjerne én ad gangen. Tegn mapperne under Knuds hjemmemappe. Hvilke tre ekstra navne ser I med `-a`? Hvad fortæller skråstregen i slutningen af et navn? Sammenlign de to svar fra `pwd`.

```bash
pwd
ls
ls -aF
ls igloo
pwd
```

## 3. Undersøg alarmen · 5 min.

Gå ind i `igloo` med `cd`. Brug `cat` til at læse målingerne og derefter loggen. I hver måling står tidspunktet før kommaet og temperaturen i °C efter. `Z` betyder UTC.

- Hvad målte sensoren før, under og efter alarmen?
- Hvor mange sekunder gik der fra `start` til `saved`?
- Kan I ud fra loggen afgøre, om sensoren målte rigtigt?

## 4. Find nattevagtens besked · 4 min.

Bliv i `igloo`. Prøv med vilje `cd temperature.csv`. Læs fejlen og tjek med `pwd`, om I flyttede jer.

Gå nu til nabomappen `notes` med ét `cd`. Læs `Night shift.txt` med `cat`. Hvordan viser I Bash, at filnavnet med mellemrum er ét argument? Brug til sidst `cd -`. Gæt først, hvor I lander.

## 5. Vis to veje til målingen · 3 min.

Gå ét niveau op fra `igloo`. Læs målingerne først med en relativ sti og så med en absolut sti. Bliv i samme mappe begge gange. Vis makkeren med `pwd`, hvorfra den relative sti gælder.

---

## Facit til fælles gennemgang

**Kortet.** [`ls`](https://gnu.org/software/coreutils/manual/coreutils.pdf#page=99) viser normalt `igloo` og `notes`. Med `-a` ser I også `.config`, `.` (her) og `..` (ét niveau op). Med `-F` sætter `ls` en skråstreg efter mapper. `ls igloo` viser filerne i mappen. Begge kald til `pwd` viser stadig Knuds øvemappe.

**Alarmen.** Sådan læser I de to filer fra deres egen mappe.

```bash
cd igloo
cat temperature.csv
cat service.log
```

Den 8. januar 2026 kl. 09.13, 09.14 og 09.15 UTC målte sensoren henholdsvis 21, 99 og 22 °C. Loggen viser ét sekund fra start til lagring. For at kontrollere de 99 °C kan I sammenligne med et andet termometer fra samme sted og tidspunkt.

**Beskeden.** Den første kommando giver fejlen `Not a directory` i en engelsksproget terminal. [`cd`](https://www.gnu.org/software/bash/manual/bash.pdf#page=55) kræver en mappe, så I bliver i `igloo`.

```bash
cd temperature.csv
pwd
cd ../notes
cat "Night shift.txt"
cd -
```

`..` fører op til Knuds øvemappe, hvorfra I kan gå ned i `notes`. Anførselstegnene holder navnet samlet. Beskeden peger på kl. 09.14 UTC. `cd -` vender tilbage til den forrige mappe, `igloo`.

**To veje.** `$knud` indeholder hele stien fra roden `/`. Bash indsætter stien, før `cat` læser filen. Begge kald viser de samme tre målinger.

```bash
cd ..
pwd
cat igloo/temperature.csv
cat "$knud/igloo/temperature.csv"
pwd
```

Prøv til sidst at gå ind i `notes`. Hvilken af de to kommandoer virker stadig uændret? Den absolutte sti virker fra begge mapper. Fra `notes` skal den relative sti nu være `../igloo/temperature.csv`.
