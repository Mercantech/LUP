-- ORDER BY med Raymond · PostgreSQL
-- https://lup.dk/slides/order-by/
-- Kør filen i en ny session. Markér derefter én opgave ad gangen,
-- og forudsig resultatet, før du kører den igen i samme session.
-- Tabellerne er midlertidige og forsvinder, når du lukker forbindelsen.
-- Datasættet følger SQL-H1/web/public/forloeb/joins/assets/minicafe.sql.

CREATE TEMP TABLE customers (
    id integer PRIMARY KEY,
    name text NOT NULL,
    city text NOT NULL
);

CREATE TEMP TABLE products (
    id integer PRIMARY KEY,
    name text NOT NULL,
    category text NOT NULL
);

CREATE TEMP TABLE orders (
    id integer PRIMARY KEY,
    customer_id integer REFERENCES customers(id),
    product_id integer NOT NULL REFERENCES products(id),
    quantity integer NOT NULL
);

INSERT INTO customers (id, name, city) VALUES
    (1, 'Anna', 'Viborg'), (2, 'Bo', 'Aarhus'), (3, 'Clara', 'Viborg');
INSERT INTO products (id, name, category) VALUES
    (1, 'Espresso', 'Drikke'), (2, 'Latte', 'Drikke'), (3, 'Croissant', 'Bagværk');
INSERT INTO orders (id, customer_id, product_id, quantity) VALUES
    (10, 1, 1, 2), (11, 2, 2, 1), (12, 1, 2, 1), (13, NULL, 1, 1);

-- Slide 2–4 · Hvilken plads beholder Bo, når du skifter retning?
SELECT id, name, city FROM customers;
SELECT id, name, city FROM customers ORDER BY name ASC;
SELECT id, name, city FROM customers ORDER BY name DESC;
-- Kun de sidste to forespørgsler bestemmer rækkefølgen. Bo står i midten i begge.

-- Slide 5–7 · Hvem kommer først i hver by?
SELECT id, name, city
FROM customers
ORDER BY city COLLATE "C" DESC, name ASC;
-- Anna, Clara, Bo. Prøv at ændre den sidste retning til DESC.

-- Slide 8–9 · Hvorfor kan bon 11, 12 og 13 alle få andenpladsen?
SELECT id, quantity FROM orders ORDER BY quantity DESC LIMIT 2;
SELECT id, quantity FROM orders ORDER BY quantity DESC, id ASC LIMIT 2;
SELECT id, quantity FROM orders ORDER BY quantity DESC, id DESC LIMIT 2;
-- Tre boner har én kop hver. Det laveste id giver bon 11, det højeste giver bon 13.

-- Slide 10 · Hvilke to boner kommer på side to?
SELECT id, quantity FROM orders ORDER BY quantity DESC, id LIMIT 2 OFFSET 0;
SELECT id, quantity FROM orders ORDER BY quantity DESC, id LIMIT 2 OFFSET 2;
-- Første side viser 10 og 11. Anden side viser 12 og 13.

-- Slide 11 · Hvor mange får en præmie, når alle på andenpladsen er med?
SELECT id, quantity FROM orders ORDER BY quantity DESC FETCH FIRST 2 ROWS WITH TIES;
SELECT id, quantity FROM orders ORDER BY quantity DESC, id FETCH FIRST 2 ROWS WITH TIES;
-- Alle fire ved sortering alene efter antal. Kun 10 og 11, hvis id også tæller.

-- Slide 12 · Følg det anonyme køb på bon 13.
SELECT id, customer_id FROM orders ORDER BY customer_id ASC, id;
SELECT id, customer_id FROM orders ORDER BY customer_id DESC, id;
SELECT id, customer_id FROM orders ORDER BY customer_id DESC NULLS LAST, id;
-- I PostgreSQL havner bon 13 henholdsvis sidst, først og sidst.

-- Slide 13 · Hvem har den mindste ordre, hvis vi tager højeste id ved lighed?
SELECT id, customer_id, quantity
FROM orders
WHERE customer_id IS NOT NULL
ORDER BY quantity ASC, id DESC
LIMIT 1;
-- Anna med bon 12.

-- Slide 14 · Hvilket navn har færrest tegn?
SELECT name, char_length(name) AS tegn
FROM customers
ORDER BY tegn, id;
-- Bo med to tegn, Anna med fire og Clara med fem.

-- Slide 15 · Prøv at skifte SUM(quantity) ud med COUNT(*).
SELECT product_id, SUM(quantity) AS kopper
FROM orders
GROUP BY product_id
ORDER BY kopper DESC, product_id;
-- Vare 1 har tre kopper, og vare 2 har to. Begge findes på to boner.

-- Slide 16 · Hvilken retning mangler foran kommaet i første forespørgsel?
SELECT id, quantity FROM orders ORDER BY quantity, id DESC LIMIT 1;
SELECT id, quantity FROM orders ORDER BY quantity DESC, id DESC LIMIT 1;
-- Første forespørgsel giver bon 13. Med DESC på begge nøgler får vi bon 10.

-- Slide 17 · Skriv selv caféens top to, før du ser løsningen.
-- Kun kendte kunder. Flest kopper først. Ved lighed vinder højeste bonnummer.
SELECT id, customer_id, quantity
FROM orders
WHERE customer_id IS NOT NULL
ORDER BY quantity DESC, id DESC
LIMIT 2;
-- Bon 10 og 12. Begge tilhører Anna.

-- Læs videre i PostgreSQLs dokumentation
-- https://www.postgresql.org/docs/16/queries-order.html
-- https://www.postgresql.org/docs/16/queries-limit.html
-- https://www.postgresql.org/docs/16/sql-select.html#SQL-LIMIT
-- https://www.postgresql.org/docs/16/collation.html
