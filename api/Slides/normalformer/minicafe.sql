-- Normalformer med Raymond
-- Kør filen i en ny PostgreSQL-session. Alle tabeller er midlertidige.
-- Udfør eksemplerne i rækkefølge. ROLLBACK rydder op efter sidste spørgsmål.
BEGIN;

CREATE TEMP TABLE kunde (
  kunde_id INT PRIMARY KEY,
  navn TEXT NOT NULL,
  by TEXT NOT NULL
);
CREATE TEMP TABLE vare (
  vare_id INT PRIMARY KEY,
  varenavn TEXT NOT NULL,
  listepris NUMERIC(8,2) NOT NULL
);
CREATE TEMP TABLE bon (
  bon_id INT PRIMARY KEY,
  kunde_id INT NOT NULL REFERENCES kunde(kunde_id)
);
CREATE TEMP TABLE linje (
  bon_id  INT REFERENCES bon(bon_id),
  vare_id INT REFERENCES vare(vare_id),
  antal INT NOT NULL CHECK (antal > 0),
  stykpris NUMERIC(8,2) NOT NULL,
  PRIMARY KEY (bon_id, vare_id)
);

INSERT INTO kunde VALUES (1, 'Anna', 'Viborg'), (2, 'Bo', 'Aarhus');
INSERT INTO vare VALUES (1, 'Espresso', 28), (2, 'Latte', 35), (3, 'Croissant', 22.50);
INSERT INTO bon VALUES (10, 1), (11, 2), (12, 1);
INSERT INTO linje VALUES (10, 1, 2, 28), (10, 3, 1, 22.50), (11, 2, 1, 35), (12, 2, 2, 32);

-- 1. Hvor mange gange står Annas aktuelle by i det samlede ordreark?
CREATE TEMP VIEW ordreark AS
SELECT b.bon_id, k.kunde_id, k.navn, k.by, v.vare_id, v.varenavn,
       v.listepris, l.antal, l.stykpris
FROM bon AS b
JOIN kunde AS k USING (kunde_id)
JOIN linje AS l USING (bon_id)
JOIN vare AS v USING (vare_id);

SELECT * FROM ordreark ORDER BY bon_id, vare_id;
UPDATE kunde SET by = 'Randers' WHERE kunde_id = 1;
SELECT bon_id, varenavn, by FROM ordreark WHERE kunde_id = 1 ORDER BY bon_id, vare_id;

-- 2. Hvorfor giver næste forespørgsel fire rækker, når der er tre boner?
SELECT b.bon_id, k.navn, v.varenavn,
       l.antal, l.stykpris
FROM bon AS b
JOIN kunde AS k USING (kunde_id)
JOIN linje AS l USING (bon_id)
JOIN vare AS v USING (vare_id)
ORDER BY b.bon_id, v.vare_id;

-- 3. Vi mister forbindelsen mellem bon og vare. EXCEPT viser kun de falske par.
WITH valgte_varer AS (
  SELECT DISTINCT kunde_id, vare_id FROM ordreark
)
SELECT bon_id, vare_id FROM bon JOIN valgte_varer USING (kunde_id)
EXCEPT
SELECT bon_id, vare_id FROM linje
ORDER BY bon_id, vare_id;

-- 4. Hvad betalte Anna, og hvad ville de samme varer koste på dagens menu?
UPDATE vare SET listepris = 30 WHERE vare_id = 1;
SELECT SUM(antal * stykpris) AS betalt, SUM(antal * listepris) AS ny_menupris
FROM ordreark
WHERE bon_id = 10;

SELECT bon_id,
       SUM(antal * stykpris) AS total
FROM linje
GROUP BY bon_id
ORDER BY bon_id;

ROLLBACK;
