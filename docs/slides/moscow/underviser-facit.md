# Underviserens facit · Udstyrslån til åbent hus

Del [elevarket](README.md), [de ni krav](krav.csv) og [issue-skabelonen](issue-skabelon.md) før timen. Gem denne fil til opsamlingen. Den fulde [case i LUP](https://lup.dk/notes/7e9c0e28-0b7c-43d7-ab51-89c6130f76c9) viser også et løsningsforslag.

## Runde 1 · En plan på 40 persontimer

Her er ét begrundet valg. Bed eleverne forsvare andre løsninger ved at demonstrere, hvad brugeren konkret kan undvære.

| Krav | Titel | Timer | MoSCoW | Begrundelse |
| --- | --- | ---: | --- | --- |
| #1 | Se ledige sæt | 7 | Must | Besøgende skal kunne vælge et ledigt sæt. |
| #2 | Reservér og vis reference | 9 | Must | Reservationen skal gemmes, og brugeren skal kunne se en gyldig reference. |
| #3 | Blokér dobbeltbooking | 5 | Must | Udlånet kan ikke levere to reservationer på ét sæt. |
| #4 | Verificér brugerrejsen | 3 | Must | Holdet skal kunne dokumentere, at minimumsforløbet fungerer før åbning. |
| #5 | Send e-mailkvittering | 5 | Should | Nemmere at finde referencen igen. Referencen står også på skærmen. |
| #6 | Filtrér på udstyrstype | 3 | Should | Brugerne sparer tid. Demolisten er kort nok til at læse manuelt. |
| #7 | Slå sæt op via QR-mærke | 4 | Could | Hurtigere opslag ved stativet. Udstyrsnummeret kan slås op manuelt. |
| #8 | Tilføj mørk tilstand | 4 | Could | Ekstra komfort ved siden af et læsbart standardtema. |
| #9 | Byg særskilt mobilapp | 18 | Won’t | Teamet har aftalt en webbaseret demo. |

| Plan | Kapacitet | Must | Should | Could | Planlagt | Uden for demoen |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Første valg | 40 t | 24 t | 8 t | 8 t | 40 t | 18 t |
| Efter fravalg | 32 t | 24 t | 8 t | 0 t | 32 t | 26 t |

Must kræver 24 af 40 timer, altså 60 %. Det er et pejlemærke i denne øvelse. De otte Could-timer giver kun fleksibilitet, så længe arbejdet stadig kan udskydes. Summen i Won’t gælder mulige senere opgaver og indgår aldrig i kolonnen Planlagt.

### Ét issue på to tavler

**#3 · Blokér dobbeltbooking** tager fem timer. Det er Must, fordi samme fysiske sæt kun kan udleveres én gang. Det kræver, at #2 kan gemme en reservation. #4 skal demonstrere begge dele.

- [ ] Givet ét ledigt sæt, når to besøgende samtidig forsøger at reservere det, så gemmes kun én reservation. Kun én besøgende får en gyldig reference.
- [ ] Den anden besøgende ser, at sættet er optaget. Når listen genindlæses, er sættet stadig optaget.

På Fremdrift flyttes #3 fra *To do* til *In progress*. Efter en vellykket demonstration af begge kriterier flyttes det til *Done*. På Prioritering står det under *Must* hele tiden. Et nyt issue er overflødigt. Begge visninger læser samme kort.

## Runde 2 · Otte timer forsvinder

Flyt #7 og #8 fra Could til Won’t. Brugeren kan finde et sæt via udstyrsnummeret og bruge standardtemaet. Planen går præcis op med 32 timer. Hvis et estimat vokser igen, må holdet genbesøge Should. Lad eleverne forklare, om #5 eller #6 skal ud først.

**Eksempel på kommentar til #7**

> Erik har godkendt, at vi udskyder QR-opslag til efter Demo 1. Holdet mistede otte timer. Vi sparer fire her, fordi besøgende stadig kan bruge udstyrsnummeret. Vi måler opslagstiden ved åbent hus og vurderer behovet før næste release.

## Runde 3 · Hvad gør vi med 33 timers Must?

#2 vokser fra 9 til 18 timer. Den foregående plan vokser fra 32 til **41 timer**. Selv hvis begge Should udgår, er minimum nu 7 + 18 + 5 + 3 = **33 timer**. Holdet mangler stadig én time.

1. **Forenkl løsningen.** Bed Erik godkende et afgrænset demolager med udvalgte sæt. Udsæt integrationen til det centrale lager, og estimér #2 igen. Hvis det kan klares på ni timer, er Must tilbage på 24 timer. Der er igen plads til otte timers Should. Kør dobbeltbookingstesten med to browsere, og genindlæs listen.
2. **Behold integrationen.** Hvis Erik fastholder det centrale lager, må teamet aftale mere kapacitet eller en anden leverance. For alene at gennemføre Must skal begge Should udgå, og mindst én ekstra persontime skal være til rådighed inden deadline. Det efterlader ingen buffer. Hvis det ikke kan lade sig gøre, skal Erik godkende en ændret aftale.

**Lyt efter i opsamlingen.** Kan gruppen skelne mellem en gyldig reference og den konkrete e-mail med referencen? Kan de forklare, hvorfor status kan ændres uden ny prioritering? Hvem kan faktisk godkende et enklere lager?
