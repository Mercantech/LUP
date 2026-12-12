# Raymonds café · Din første SELECT

[Start præsentationen](https://lup.dk/slides/sql-select) · [Se søgningen i Viborg](https://lup.dk/slides/sql-select#viborg) · [Prøv selv på tavlen](https://lup.dk/slides/sql-select#proev-selv)

## Gør caféen klar

Åbn en ny forbindelse til en PostgreSQL-øvelsesdatabase. Kør hele [cafe.sql](cafe.sql) én gang, og skriv dine forespørgsler i samme SQL-vindue. Tabellerne er midlertidige og forsvinder, når du lukker forbindelsen. I SQL-H1's caféøvelse findes tabellerne allerede, så der kan du gå direkte til opgaverne.

| Tabel | Én række beskriver | Kolonner |
| --- | --- | --- |
| `customers` | En kunde | `id`, `name`, `city`, `email`, `created_at` |
| `products` | En vare | `id`, `name`, `category`, `price`, `in_stock` |

## Følg med på tavlen

I [eksempler.sql](eksempler.sql) finder du 25 forespørgsler med samme numre som på tavlen. Markér og kør én ad gangen. På [slide 11](https://lup.dk/slides/sql-select#viborg) kan du sætte en finger på hver række, hvor `city` er Viborg, og derefter læse navnene i kolonnen `name`.

På [slide 30](https://lup.dk/slides/sql-select#proev-selv) kan I ændre kolonner og by direkte i koden. Vælg først `name` og Viborg, og tryk Kør. Skift til `city, name`. Hvad ændrede sig? Vælg nu Odense. Hvad kan du stadig se i resultatet? På tavlen bruges faste valg og lokale cafédata. Du kan skrive frit i din SQL-editor.

## Seks opgaver

Gæt før hver kørsel, hvilke kolonner svaret får, og hvor mange rækker der kommer med. Sammenlign dit gæt med resultatet.

1. **Kundelisten.** Raymond skal bruge alle kundernes navne. Prøv den første forespørgsel. Hvad vælger `name`, og hvor leder `FROM`?

   ```sql
   SELECT name FROM customers;
   ```

2. **Lokale kunder.** Tilføj `WHERE city = 'Viborg'` før semikolonet. Hvem er tilbage? Hvorfor kan du bruge byen som filter, selv om svaret kun viser navne?
3. **Prisskilte.** Hent varens navn og pris for alle varer. Brug et komma mellem de to kolonnenavne.
4. **Højst 35 kr.** Vis stadig navn og pris. Brug `<=` til at finde alle varer, der koster højst 35 kr. Prøv også `<`. Hvilken vare forsvinder?
5. **Noget at drikke.** Brug igen grænsen på højst 35 kr. Tilføj `AND`, så du kun får varer i kategorien `'Drikke'`. Kan du forklare, hvorfor croissanten falder fra?
6. **De to billigste på lager.** Se på alle kategorier igen. Behold prisgrænsen, og kræv `in_stock = TRUE`. Vis navn og pris på de to billigste varer. Brug `ORDER BY` til at sortere efter pris, laveste først, og `LIMIT 2` til at stoppe efter to rækker. Hvorfor mangler chokoladebollen?

## Tjek dine svar

Åbn [facit.sql](facit.sql) og kør én løsning ad gangen. Uden `ORDER BY` kan rækkerne komme i en anden rækkefølge. Sammenlign kolonnerne og de enkelte værdier.
