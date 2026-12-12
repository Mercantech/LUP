-- Raymonds café · Løsninger
-- Kør én forespørgsel ad gangen i den forbindelse, hvor du kørte cafe.sql.

-- 1. SELECT vælger én kolonne. FROM angiver kundetabellen.
-- Alle seks kunder kommer med.
SELECT name FROM customers;

-- 2. WHERE undersøger city i hver række. SELECT viser kun navnet.
-- Tre navne matcher: Anna Jensen, Clara Holm og Freja Olsen.
SELECT name FROM customers WHERE city = 'Viborg';

-- 3. Kommaet adskiller de to kolonner på prisskiltet.
-- Der er otte varer. Espresso har fx prisen 28.00.
SELECT name, price
FROM products;

-- 4. Grænsen er med, når vi bruger <=.
-- Espresso, Latte, Croissant, Te og Chokoladebolle giver fem rækker.
-- Med < 35 forsvinder Latte, som koster præcis 35 kr.
SELECT name, price
FROM products
WHERE price <= 35;

-- 5. Begge krav skal være opfyldt for den samme vare.
-- Espresso, Latte og Te bliver tilbage. Croissant er bagværk.
SELECT name, price
FROM products
WHERE price <= 35 AND category = 'Drikke';

-- 6. Chokoladebolle er udsolgt. Blandt de øvrige varer inden for
-- budgettet kommer Croissant (22.50) først og Te (25.00) som nummer to.
-- Ved samme pris afgør det laveste id rækkefølgen.
SELECT name, price
FROM products
WHERE price <= 35 AND in_stock = TRUE
ORDER BY price ASC, id ASC
LIMIT 2;
