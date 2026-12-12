-- SELECT i SQL med Raymond · 25 eksempler fra præsentationen
-- Kør cafe.sql først i samme PostgreSQL-forbindelse, eller brug caféen i SQL-H1.
-- Markér én forespørgsel ad gangen. Prøv at gætte svaret, før du kører den.
-- Rækkernes rækkefølge kan variere, når der ikke står ORDER BY.

-- Slide 6 · Hent alle kundernes navne
SELECT name
FROM customers;

-- Slide 7 · Hvad gemmer der sig bag stjernen?
SELECT *
FROM customers;

-- Slide 8 · Hent navn og by i samme svar
SELECT name, city
FROM customers;

-- Slide 9 · Hvad sker der, hvis vi bytter om?
SELECT city, name
FROM customers;

-- Slide 10 · Giv kolonnerne danske overskrifter
SELECT name AS kunde, city AS by
FROM customers;

-- Slide 11 · Hvem bor i Viborg? Brug WHERE
SELECT name
FROM customers
WHERE city = 'Viborg';

-- Slide 12 · Skift kun byen til Aarhus
SELECT name
FROM customers
WHERE city = 'Aarhus';

-- Slide 13 · Hvad betyder et tomt resultat?
SELECT name, city
FROM customers
WHERE city = 'Odense';

-- Slide 14 · Hvem mangler en e-mailadresse?
SELECT name
FROM customers
WHERE email IS NULL;

-- Slide 15 · Find navne, der begynder med A
SELECT name
FROM customers
WHERE name LIKE 'A%';

-- Slide 16 · Hvilke navne ender på sen?
SELECT name
FROM customers
WHERE name LIKE '%sen';

-- Slide 17 · Hvor mange byer har vi?
SELECT city
FROM customers;

-- Slide 18 · Vis hver by én gang
SELECT DISTINCT city
FROM customers;

-- Slide 19 · Hvad koster varerne i caféen?
SELECT name, price
FROM products;

-- Slide 20 · Hvad koster én espresso?
SELECT price
FROM products
WHERE name = 'Espresso';

-- Slide 21 · Hvad kan jeg købe for under 35 kr.?
SELECT name, price
FROM products
WHERE price < 35;

-- Slide 22 · Hvad ændrer ét lighedstegn?
SELECT name, price
FROM products
WHERE price <= 35;

-- Slide 23 · Kun drikke til højst 35 kr.
SELECT name, price
FROM products
WHERE price <= 35 AND category = 'Drikke';

-- Slide 24 · Hvad hvis én betingelse er nok?
SELECT name, city
FROM customers
WHERE city = 'Viborg' OR city = 'Aarhus';

-- Slide 25 · Fra 25 til 35 kr. inklusive
SELECT name, price
FROM products
WHERE price BETWEEN 25 AND 35;

-- Slide 26 · Sæt den laveste pris øverst
SELECT name, price
FROM products
ORDER BY price ASC;

-- Slide 27 · Hvilke to varer er billigst?
SELECT name, price
FROM products
ORDER BY price ASC
LIMIT 2;

-- Slide 28 · Er den billigste vare på lager?
SELECT name, price
FROM products
WHERE in_stock = TRUE
ORDER BY price ASC
LIMIT 2;

-- Slide 31 · Din tur. Hvad koster bagværket?
SELECT name, price
FROM products
WHERE category = 'Bagværk';

-- Slide 32 · Hvem får vi tilbage?
SELECT name AS kunde
FROM customers
WHERE city = 'Viborg' AND name LIKE '%sen';
