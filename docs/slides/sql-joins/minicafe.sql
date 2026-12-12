-- SQL JOINs med Raymond · PostgreSQL 16
-- Brug en ny forbindelse. Kør fra BEGIN til og med de tre INSERT først.
-- Gæt på resultatet før hver SELECT. Kør i samme forbindelse hele vejen.
-- ROLLBACK til sidst fjerner både øvelsesdata og midlertidige tabeller.
BEGIN;

CREATE TEMPORARY TABLE customers (
    id integer PRIMARY KEY,
    name text NOT NULL,
    city text NOT NULL
);
CREATE TEMPORARY TABLE products (
    id integer PRIMARY KEY,
    name text NOT NULL,
    category text NOT NULL
);
CREATE TEMPORARY TABLE orders (
    id integer PRIMARY KEY,
    customer_id integer REFERENCES customers(id),
    product_id integer NOT NULL REFERENCES products(id),
    quantity integer NOT NULL
);

INSERT INTO pg_temp.customers (id, name, city) VALUES
    (1, 'Anna', 'Viborg'), (2, 'Bo', 'Aarhus'), (3, 'Clara', 'Viborg');
INSERT INTO pg_temp.products (id, name, category) VALUES
    (1, 'Espresso', 'Drikke'), (2, 'Latte', 'Drikke'), (3, 'Croissant', 'Bagværk');
INSERT INTO pg_temp.orders (id, customer_id, product_id, quantity) VALUES
    (10, 1, 1, 2), (11, 2, 2, 1), (12, 1, 2, 1), (13, NULL, 1, 1);

-- 1. Hvor mange mulige par findes der? Hvilke opfylder betingelsen?
SELECT c.name AS kunde, o.id AS ordre, c.id = o.customer_id AS passer
FROM customers AS c CROSS JOIN orders AS o
ORDER BY c.id, o.id;
-- 3 × 4 giver 12 par. Tre giver TRUE. For ordre 13 bliver alle tre svar NULL.

-- 2. Begge tabeller har et id. Hvad sker der, hvis vi forbinder dem direkte?
SELECT c.name AS kunde, o.id AS ordre
FROM customers AS c INNER JOIN orders AS o ON c.id = o.id
ORDER BY c.id, o.id;
-- Ingen rækker. Kundenumrene er 1–3, og ordrenumrene er 10–13.
-- Selv hvis tallene faldt sammen, ville de identificere forskellige ting.

-- 3. Følg Clara og ordre 13 gennem fire varianter. Hvor tit står Anna der?
SELECT c.name AS kunde, o.id AS ordre
FROM customers AS c INNER JOIN orders AS o ON c.id = o.customer_id
ORDER BY c.id NULLS LAST, o.id NULLS LAST;
-- Tre par med match. Anna har ordre 10 og 12. Bo har ordre 11.

SELECT c.name AS kunde, o.id AS ordre
FROM customers AS c LEFT JOIN orders AS o ON c.id = o.customer_id
ORDER BY c.id NULLS LAST, o.id NULLS LAST;
-- Fire rækker. Clara får NULL i ordrekolonnen.

SELECT c.name AS kunde, o.id AS ordre
FROM customers AS c RIGHT JOIN orders AS o ON c.id = o.customer_id
ORDER BY c.id NULLS LAST, o.id NULLS LAST;
-- Fire rækker. Ordre 13 får NULL i kundekolonnen. Clara er væk.

SELECT c.name AS kunde, o.id AS ordre
FROM customers AS c FULL OUTER JOIN orders AS o ON c.id = o.customer_id
ORDER BY c.id NULLS LAST, o.id NULLS LAST;
-- Fem rækker. Både Clara og den anonyme ordre kommer med.

-- 4. Hvem har ingen ordrer? Prøv to måder at stille samme spørgsmål på.
SELECT c.name AS kunde
FROM customers AS c LEFT JOIN orders AS o ON c.id = o.customer_id
WHERE o.id IS NULL
ORDER BY c.id;

SELECT c.name AS kunde
FROM customers AS c
WHERE NOT EXISTS (SELECT 1 FROM orders AS o WHERE o.customer_id = c.id)
ORDER BY c.id;
-- Begge finder Clara. Enhver rigtig ordre har et id, også den anonyme.

-- 5. Hvad sker der med Bo og Clara, når vi flytter kravet om mindst to stk.?
SELECT c.name AS kunde, o.id AS ordre
FROM customers AS c
LEFT JOIN orders AS o ON c.id = o.customer_id AND o.quantity >= 2
ORDER BY c.id, o.id;
-- ON afgør, hvilke ordrer der matcher. Anna får 10. Bo og Clara får NULL.

SELECT c.name AS kunde, o.id AS ordre
FROM customers AS c LEFT JOIN orders AS o ON c.id = o.customer_id
WHERE o.quantity >= 2
ORDER BY c.id, o.id;
-- WHERE beholder kun rækker, hvor kravet er sandt. Kun Anna med 10 er tilbage.

-- 6. Hvad tæller vi for Clara? Hvor mange varer købte Anna?
SELECT c.name AS kunde, COUNT(*) AS raekker, COUNT(o.id) AS ordrer,
       COALESCE(SUM(o.quantity), 0) AS stk
FROM customers AS c LEFT JOIN orders AS o ON c.id = o.customer_id
GROUP BY c.id, c.name
ORDER BY c.id;
-- Anna (2, 2, 3), Bo (1, 1, 1), Clara (1, 0, 0).
-- COUNT(o.id) springer NULL over. COALESCE giver 0, når summen er NULL.

-- 7. Hvad købte den anonyme gæst? Hvilke ordrer kommer med?
SELECT o.id AS ordre, c.name AS kunde, p.name AS vare, o.quantity AS stk
FROM orders AS o
LEFT JOIN customers AS c ON c.id = o.customer_id
INNER JOIN products AS p ON p.id = o.product_id
ORDER BY o.id;
-- Alle fire ordrer har et gyldigt produkt. Ordre 13 er én Espresso uden kundenavn.

-- 8. Hvilken vare har ingen købt? Start på den side, der skal bevares.
SELECT p.name AS vare
FROM products AS p LEFT JOIN orders AS o ON p.id = o.product_id
WHERE o.id IS NULL
ORDER BY p.id;
-- Croissant.

-- 9. To ordrer fra samme kunde. Hvorfor ser vi fem par?
SELECT a.customer_id AS kunde, a.id AS foerste, b.id AS anden
FROM orders AS a INNER JOIN orders AS b ON a.customer_id = b.customer_id
ORDER BY a.customer_id, a.id, b.id;
-- Anna giver (10,10), (10,12), (12,10), (12,12). Bo giver (11,11).
-- Ordre 13 matcher heller ikke sig selv, fordi NULL = NULL giver NULL.

SELECT a.customer_id AS kunde, a.id AS foerste, b.id AS anden
FROM orders AS a INNER JOIN orders AS b
  ON a.customer_id = b.customer_id AND a.id < b.id
ORDER BY a.customer_id, a.id, b.id;
-- Kun Annas (10,12). Det mindste id skal stå først, og id'erne skal være forskellige.

-- 10. Kan du bruge samme regel til at finde kundepar i samme by?
SELECT a.name AS kunde_a, b.name AS kunde_b, a.city AS bynavn
FROM customers AS a INNER JOIN customers AS b
  ON a.city = b.city AND a.id < b.id
ORDER BY a.id, b.id;
-- Anna og Clara i Viborg.

-- 11. Clara køber én Espresso. Hvilke rækker ændrer sig i de to resultater?
INSERT INTO pg_temp.orders (id, customer_id, product_id, quantity) VALUES (14, 3, 1, 1);

SELECT c.name AS kunde, o.id AS ordre
FROM customers AS c INNER JOIN orders AS o ON c.id = o.customer_id
ORDER BY c.id NULLS LAST, o.id NULLS LAST;

SELECT c.name AS kunde, o.id AS ordre
FROM customers AS c LEFT JOIN orders AS o ON c.id = o.customer_id
ORDER BY c.id NULLS LAST, o.id NULLS LAST;
-- Begge giver nu fire rækker. INNER får et nyt par. I LEFT skifter Claras NULL til 14.

ROLLBACK;
