-- Raymonds café · PostgreSQL
-- Kør filen én gang i en ny forbindelse. Bliv i den forbindelse under øvelserne.
-- De to tabeller forsvinder, når forbindelsen lukkes.
BEGIN;

CREATE TEMP TABLE customers (
  id SERIAL PRIMARY KEY,
  name TEXT NOT NULL,
  city TEXT NOT NULL,
  email TEXT,
  created_at DATE NOT NULL DEFAULT CURRENT_DATE
);

CREATE TEMP TABLE products (
  id SERIAL PRIMARY KEY,
  name TEXT NOT NULL,
  category TEXT NOT NULL,
  price NUMERIC(10,2) NOT NULL,
  in_stock BOOLEAN NOT NULL DEFAULT TRUE
);

INSERT INTO pg_temp.customers (name, city, email, created_at) VALUES
  ('Anna Jensen', 'Viborg', 'anna@example.com', '2024-01-10'),
  ('Bo Nielsen', 'Aarhus', 'bo@example.com', '2024-02-15'),
  ('Clara Holm', 'Viborg', NULL, '2024-03-01'),
  ('David Lund', 'Aalborg', 'david@example.com', '2024-03-20'),
  ('Eva Mikkelsen', 'Aarhus', 'eva@example.com', '2024-04-01'),
  ('Freja Olsen', 'Viborg', 'freja@example.com', '2024-04-12');

INSERT INTO pg_temp.products (name, category, price, in_stock) VALUES
  ('Espresso', 'Drikke', 28.00, TRUE),
  ('Latte', 'Drikke', 35.00, TRUE),
  ('Croissant', 'Bagværk', 22.50, TRUE),
  ('Sandwich', 'Mad', 48.00, TRUE),
  ('Te', 'Drikke', 25.00, TRUE),
  ('Chokoladebolle', 'Bagværk', 18.00, FALSE),
  ('Smoothie', 'Drikke', 42.00, TRUE),
  ('Saladsandwich', 'Mad', 52.00, TRUE);

COMMIT;
