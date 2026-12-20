type HintQuestion = { id: string; kind: string; prompt: string; options: string[] };

// The same ID can occur in different published revisions. Match the learner-visible
// content as well, so an edited exercise gets a general hint until reviewed.
// To update a key, run hintKey(template.characterSlug, question) on the source
// question in api/KnowledgeChecks/CharacterTemplates.json. Never ship the answer key.
function hintKey(slug: string, question: HintQuestion) {
  const values = [slug, question.id.toLowerCase(), question.kind, question.prompt, ...question.options];
  const text = values.map(value => value.trim().normalize('NFC').replace(/\r\n/g, '\n')).join('\u001f');
  let key = 0;
  for (let i = 0; i < text.length; i++) key = Math.imul(key, 31) + text.charCodeAt(i);
  return key >>> 0;
}

export function questionHint(slug: string | undefined, question: HintQuestion): string {
  const hint = slug && hints[hintKey(slug, question)];
  if (hint) return hint;
  switch (question.kind) {
    case 'multiple':
      return 'Prøv hvert valg for sig. Find en grund til at tage det med, eller et eksempel hvor det falder igennem. Der kan være flere rigtige.';
    case 'boolean':
      return 'Prøv at finde ét eksempel, der bryder udsagnet. Læg især mærke til ord som »altid«, »aldrig« og »kun«.';
    case 'short':
      return 'Sig svaret højt med dine egne ord. Se så efter, om opgaven beder om et navn, en værdi eller en forklaring, og skriv kun den del.';
    default:
      return 'Dæk svarene til, og formulér dit eget bud. Hvis du er i tvivl mellem to valg, så find den detalje i spørgsmålet, der skiller dem ad.';
  }
}

const hints: Readonly<Record<number, string>> = {
  // lupp-gameplay-loop
  1543952398: 'Jeg fryser billedet lige før figuren flytter sig. Hvilket signal er allerede nået fra spilleren ind i spillet?',
  428601282: 'Kan du læse valget som »hvis … så …«? Du skal kunne pege på både det, der udløser noget, og det, spillet gør bagefter.',
  2365527332: 'Hænderne væk fra tasterne et øjeblik. Hvad kan spilleren selv opfatte lige efter kontakten med runen?',
  4075808578: 'Tegn en ring med pilene. Kan spilleren nå runen, før den tæller, og bruge det, der skete, til at starte næste tur?',
  3603582398: 'Afspil kun det halve sekund omkring berøringen. Hvilken ændring ville spilleren opdage netop dér, hvis runen blev registreret?',
  2760143076: 'Forestil dig, at jeg tier stille under hele prøven. Hvordan kan spilleren vise mig, at signalet blev forstået alle tre gange?',

  // vatson-mindste-prototype
  3234032875: 'Jeg skriver to spørgsmål i ringmappen. Hvem skal bruge løsningen? Hvad skal personen kunne afgøre fra sin plads?',
  1888407890: 'Jeg giver bordmodellen to stillinger. Hvad er det mindste, der skal til, for at en kollega på afstand kan kende forskel?',
  718635151: 'Stil dig ved arbejdsbordet med ryggen til styringen. Hvad kan du stadig aflæse, når modellen har behandlet signalet?',
  2031822043: 'Tegn en tabel med én række for hver portstilling. Udfyld kolonnen for lys ud fra ordet »kun«.',
  3388466029: 'Jeg fører porten langsomt den sidste centimeter. Hvad vil du holde øje med for at finde det øjeblik, hvor signalet kommer for tidligt?',
  1212063974: 'Læg din notits i min ringmappe og gå hjem. Kan jeg stille modellen op på samme måde og afgøre, om jeg ser den samme fejl?',

  // gummianden-find-fejlen
  3394424568: 'Rap! Kan du få fejlen til at ske to gange i træk? Skriv de to tal fra den første ekspedition på en seddel, før du prøver igen.',
  2877652734: 'Regn kundens pris på papir, og skriv så beløbet fra skærmen ved siden af. Hvilket tal kommer fra kravet, og hvilket kommer fra programmet?',
  2863502532: 'Jeg vil læse variablen, mens programmet holder pause. Hvornår er den klar, men endnu ikke nået ud til kunden?',
  1573990674: 'Giv hver bolle en prik på papir. Regn parentesen ud alene, og sammenlign tallet med dine prikker.',
  987254523: 'Prøv at afsløre en ekstra bolle både i kundens oprindelige køb og i en helt tom pose. Hvad bør hver pose koste?',
  1991553603: 'Kør prøven i tankerne med begge versioner af formlen. Kan den bestå med den nye og slå fejl med den gamle?',

  // raymond-manglende-raekke
  2489975043: 'Tegn caféens kundekort med navn, by og telefon. Forestil dig nu, at du streger »city« ud af forespørgslen. Hvad forsvinder fra visningen?',
  1565411115: 'Lad en kunde fra Skive og en fra Viborg møde betingelsen én ad gangen. Hvad sker der med hver af dem i resultatet?',
  3650197746: 'Skriv forbogstaverne A, C og F på hver sin seddel. Forestil dig, at du følger alfabetet i faldende orden. Hvilken ende begynder du i?',
  2414635088: 'Jeg leder med lup efter det sted, hvor en kunde fra Aarhus kan blive valgt fra. Hvilket led i forespørgslen træffer den beslutning?',
  3510034050: 'Del opgaven i to. Hvem skal med på gæstelisten, og hvem skal stå øverst, når både Anna og Freja er med?',
  2902813282: 'Forestil dig, at databasen læser kundekortene fra den anden ende i morgen. Hvor i forespørgslen står der, hvem der skal stå først?',

  // bilbo-bestillingsseddel-api
  3578729084: 'Boden har endnu ikke givet den nye seddel et nummer. Hvilke ruter kan kassen bruge allerede nu, og hvilken handling beder den om?',
  2098184090: 'Forestil dig, at kunden selv kan ændre alt på sedlen. Hvilke oplysninger beskriver kundens ønske, og hvilke må kun boden bestemme?',
  2428623926: 'Ruten er fundet, og boden har læst sedlen. Hvad skal kunden kunne rette på den, før vi kan tage imod ordren?',
  2474215006: 'Forestil dig, at du får en kvittering på en helt ny ordre. Kan du se, at den er oprettet, og finde netop din ordre igen?',
  757042518: 'Tegn alle tilladte antal på en tallinje. Gå ét helt trin udad fra hver ende af det markerede område.',
  4125960558: 'Hvis jeg fyldte hylden op nu, kunne præcis den samme seddel så bruges? Det fortæller dig, hvor problemet ligger.',

  // chameleon-modellens-genvej
  2093005264: 'Jeg spiller et klip, viser det rigtige mærke og lader modellen rette sine vægte. Hvilken bunke må jeg tage det klip fra?',
  579109329: 'Der er tre trin på lydprøven. Først lærer modellerne, så vælger vi én, og til sidst vurderer vi vinderen. Hvilken bunke hører til midterste trin?',
  679902233: 'Hold spilleteknikken helt ens og flyt musikeren. Hvilken reaktion ville få dig til at mistænke, at modellen lytter til baggrunden?',
  1482373062: 'En musiker kan lære et bestemt stykke udenad og stadig have svært ved et nyt. Hvilken forskel mellem de to sæt lydklip bør du undersøge?',
  2691044128: 'Et gennemsnit husker lidt om alle de klip, det er regnet ud fra. Prøv at følge et enkelt testklip. Kan det påvirke skalaen under indlæringen?',
  4124295202: 'Så snart jeg ændrer modellen på grund af en bedømmelse, har den fået hjælp af dommeren. Hvornår er alle beslutninger truffet?',

  // whale-dockerfile-til-tjeneste
  1379717895: 'Forestil dig en helt tom maskine på kajen. Hvad har den brug for at få at vide, før den kan fremstille den første pakke til kajstatus?',
  3212815301: 'Jeg kan starte tre kopier fra den samme pakke og stoppe én af dem. Hvad er det, jeg har tre af?',
  948335842: 'Jeg vil give web og database hver sin plads i planen. Hvad skal Compose vide om hver af dem for at få dem i gang?',
  1461010008: 'Forestil dig, at hele den gamle containers skrivbare lag forsvinder. Hvor kan målingerne ligge, så de stadig kan hentes om bord?',
  592126729: 'Følg to ting hver for sig gennem udskiftningen. Hvor kommer programfilerne fra, og hvor blev gårsdagens målinger gemt?',
  2234083186: 'Jeg vil opdage et ugyldigt felt i YAML-filen, mens alt stadig ligger stille ved kajen. Hvilket værktøj skal forstå hele planen?',

  // bee-alarmen-i-bistadet
  812103874: 'Der var planlagt en opdatering klokken ti, da alarmen gik. Hvad kan vise, om det var samme tjeneste og præcis samme hændelse?',
  4223588515: 'Min log siger 10.00 UTC, og din siger 11.00 dansk vintertid. Kan det være samme øjeblik? Hvad nu, hvis mit ur går to minutter for stærkt?',
  1013777692: 'Skriv en kort besked, så vagten kan finde hændelsen og vurdere konsekvensen. Hvad har vagten faktisk brug for at vide om øvelsen?',
  2948759251: 'Tegn en ring om den del af stadet, vi har grund til at undersøge. Hvad kan vi gøre inden for ringen og stadig forklare forløbet bagefter?',
  3387509129: 'En tavs alarm kan også skyldes, at ingen bruger tjenesten. Hvad vil du se en elev kunne gøre igen, før vagten giver grønt lys?',
  3078490552: 'Forestil dig, at samme alarm går i morgen. Hvilken ændring fra dagens øvelse kan vi se virkningen af, når den næste vagt reagerer?',

  // bat-stol-paa-ekko
  2106542163: 'Tegn sensoren og fladen. Følg pulsen fra det sted, hvor uret starter, til det sted, hvor uret stopper. Hvor mange gange krydser den mellemrummet?',
  3332564571: 'Træk målebåndets tal fra hver aflæsning. Ligger forskellene på samme side af nul, og hvad kan du bruge det mønster til?',
  3800826617: 'Stil målingerne på række efter størrelse. Tag den mindste og den største væk på samme tid. Hvad står tilbage?',
  3098017633: 'Forestil dig to beskeder fra sensoren. Den ene siger, at noget er helt tæt på. Den anden siger, at tiden løb ud. Kan vi kende forskel?',
  3918315160: 'Jeg vil vide, hvor meget tallene svinger, og om jeg fik et tal ved hvert forsøg. Hvad skal med i min målebog?',
  4194734510: 'Sæt en streg på arket for hvert ekko, der udeblev. Hvor mange afstande har du nu, som portens beslutningsregel kan bruge?',

  // beaver-test-der-passer-paa-adgangen
  2824145616: 'Forestil dig to brugere med hver sit dokument. Begge kan vise gyldigt ID. Hvad skal serveren sammenligne for at skelne deres to situationer?',
  138799134: 'Jeg åbner først slusen, når en regel viser, at det er tilladt. Hvad kan appen faktisk afgøre, når den regel er væk?',
  3859548073: 'Behold dokumentet og skift kun personen i testen. Hvilke to udfald skal du kunne skelne for at bevise ordet »kun«?',
  303263023: 'Et HTTP-svar har både en statuslinje og en krop. Hvis dokumentet indeholder en særlig testsætning, hvad bør du så undersøge i kroppen?',
  3731519107: 'Tænk på en sluse, der åbner for alle. Ville den bestå prøven med ejeren alene? Hvad fortæller den anden prøve dig?',
  2038364463: 'En kollega ændrer adgangsreglen om seks måneder. Hvor kan testen ligge, så den bliver kørt, selv hvis kollegaen aldrig har mødt dig?',

  // fox-hvilket-testtilfaelde
  3113722824: 'Jeg sætter poten på den korteste tilladte lånetid på tallinjen. Hvor lander jeg, hvis jeg går ét helt skridt mod venstre?',
  1105057461: 'Markér den sidste dag, der stadig ligger inden for reglen. Hvilket svarskift forventer du ved at lægge en dag til?',
  2750499033: 'Tag et billede af skærmen og et af lånelisten efter forsøget. Hvad skal hvert af de to billeder bevise?',
  1670257000: 'Bæver har kun din seddel og en kopi af formularen. Kan han gentage prøven og pege på præcis den regel, der blev brudt?',
  1799878572: 'Tegn en streg rundt om de systemer og data, I har fået tilladelse til at afprøve. Hvor på tegningen ligger kollegaens forslag?',
  1776243108: 'En rettelse kan godt ramme for hårdt. Hvilke to naboværdier afslører både den gamle fejl og en for stram grænse?',

  // raymond-forbind-tabeller
  4120687225: 'Anna afgiver to ordrer. Tegn de tre rækker på papir. Hvilket nummer må gå igen på begge ordresedler uden at gøre dem til den samme ordre?',
  391081007: 'Giv kunden nummer 7 og ordren nummer 53. Hvor på ordresedlen kan du finde et 7-tal, og hvilken kolonne på kundekortet matcher det?',
  2288345408: 'Tag én ordreseddel ad gangen, og læg den ved det kundekort, tallet peger på. Skriv én linje for hvert par, du kan danne.',
  1567280649: 'Begynd med hver kunde til venstre. Hvor mange sedler kan du lægge ved hvert kort, og hvad skriver SQL i tomme felter fra højre side?',
  3814466392: 'Tegn den række, en kunde uden køb får efter sammenkoblingen. En optælling af en kolonne springer NULL over. Hvilket felt er tomt i rækken?',
  82319867: 'Prøv med en kunde, hvis eneste ordre er lukket. Skal betingelsen afgøre, hvilke sedler der matcher, eller om kunden skal ud af den færdige liste?',

  // bilbo-en-ordre-pr-noegle
  2117940685: 'Antag, at jeg allerede lagde sedlen i bakken, og kun kvitteringen gik tabt. Hvordan kan jeg genkende både sedlen og det, kunden bad om?',
  2364347841: 'Læg de to sedler oven på hinanden. Er alle felter, der beskriver købet, stadig ens? Læs så den del af aftalen om genbrug af nøgler.',
  2320990575: 'Tegn to kunder med samme nøgle. Lad derefter to servere læse en tom ordreliste samtidig. Hvilke valg klarer begge prøver?',
  1021713204: 'Hvorfor er hylden tom? Tænk over, hvad der skete med det sidste glas, da jeg skrev den første kvittering.',
  757661032: 'Forestil dig, at et salg kun må tælle, hvis både seddel og lager stemmer. Hvilke ændringer hører til det forsøg, der fejlede?',
  144766512: 'Jeg tæller både kvitteringer og glas. Hvad kan du lære ved at sammenligne de to svar, og hvad kan kun et kig i databasen bekræfte?',

  // whale-compose-fejlfinding
  3199576375: 'En stoppet container har stadig en status. Kig efter en oversigt, hvor den heller ikke forsvinder, når den sidste proces er afsluttet.',
  717676562: 'Følg det samme kald fra kajen og hele vejen ind. Hvad skal du kende for at skelne den oprindelige fejl fra ventetiden længere ude?',
  1189812953: 'Forestil dig, at vi fjerner portmappingen på værten. De to tjenester deler stadig et netværk. Hvem skal API’et finde dér, og på hvilken port?',
  1378125936: 'Læs felterne fra venstre mod højre som værtsadresse, værtsport og containerport. Tegn en pil fra browseren og en fra nabocontaineren.',
  2140379156: 'En proces kan være startet, mens databasen stadig indlæser data. Hvilket signal kan fortælle Compose, at den faktisk kan tage imod API’et?',
  841752644: 'Tegn to ruter, én fra målingen inde i containeren og én fra brugerens skærm. Hvilke led passerer kun brugerens kald?',

  // lupp-playtest-naeste-aendring
  4101776923: 'Når jeg siger opgaven højt, må jeg ikke komme til at undervise spilleren i reglen. Kan spilleren høre målet og stadig selv opdage vejen?',
  3734919228: 'Forestil dig, at vi kun har en video med lyd. Hvilke notater kan en kollega bekræfte ved at spole tilbage til portalen?',
  1180832198: 'Lyt til første halvdel af dit spørgsmål. Har du allerede foreslået en forklaring, før spilleren overhovedet får lov at svare?',
  607421148: 'Frys billedet dér, hvor tre spillere gik i stå. Kan du gøre den manglende information tydelig netop dér og lade spillereglen være den samme?',
  3348923573: 'Vi undersøger den allerførste tur. Hvad bør være ens på de to baner, og hvad sker der, hvis spillerne kan huske løsningen?',
  4126364215: 'Flyt én spiller fra succes til stop i den sidste gruppe. Hvor meget ændrer andelen sig? Lad det styre, hvor sikkert du udtaler dig.',

  // bat-millis-uden-pause
  3102391356: 'Tegn en tidslinje fra 0 til 200 ms. Læg et kort tryk fra 50 til 80 ms. Hvornår når koden frem til at kigge efter det?',
  2072588034: 'Prøv hver betingelse med en start ved 73 ms og to aflæsninger ved 272 og 274 ms. Den første skal give falsk og den anden sand.',
  2745310622: 'Ved 221 ms vil du kun have én millisekund på stopuret. Hvilken begivenhed skal nulstille det, hvis det også skal kunne nå helt op på 200?',
  1143385581: 'Forestil dig en tur gennem løkken, hvor ekkoet stadig mangler. Kan knappen blive læst nu, og findes der en vej videre, hvis ekkoet aldrig kommer?',
  177521766: 'Skriv enhed efter hvert tal. Kan uret skelne to flanker med 350 mikrosekunder imellem, og hvad svarer 200 ms til på det samme ur?',
  1219304717: 'Prøv først en tæller fra 0 til 9. Fra 8 til 1 går der tre trin, fordi 9 til 0 også tæller. Brug samme metode med en omgang på 2³² trin.',

  // gitmejsen-fra-commit-til-merge
  3570970687: 'Om et halvt år leder jeg efter de nye mål blandt 30 ændringer i samme fil. Hvilken linje i historikken kan jeg genkende uden at åbne filen?',
  3197975948: 'Tegn historikken som prikker med navneskilte. Du har lige lavet et skilt mere. Har du også gemt en ny version af filerne endnu?',
  647444772: 'Jeg skal både kunne læse fortiden, se én kort linje pr. ændring og begrænse visningen til en bestemt sti. Find alle tre dele i kommandoen.',
  2186787288: 'Tegn filen før pausen, under fejlrettelsen og efter pausen. Hvilke to handlinger flytter det halvfærdige arbejde ud af filen og ind igen?',
  1715658638: 'Vi har to opgaver. Først skal vi afgøre, hvad der skal stå om åbningen. Så skal Git kunne se, at vi er færdige med filen.',
  2674311032: 'Forestil dig, at main flytter sig ti commits længere frem. Hvilken slags navn kan blive siddende på den version, vi udgav i dag?',

  // karla-flutter-mobil-og-tablet
  2803200382: 'Skitsér et træ med opskriften øverst. Hvilke dele af kortet skal kunne skifte indhold eller reagere på et tryk hver for sig?',
  932224510: 'Åbn appen på den samme tablet, først i fuld skærm og så i et smalt vindue ved siden af en anden app. Hvad har ændret sig?',
  4183762855: 'Jeg kan ændre en boolesk værdi i hukommelsen, mens det gamle hjerte stadig vises. Hvordan får Flutter besked om at tegne det igen?',
  556780529: 'Jeg står i køkkenet, og forbindelsen er lige røget. Hvad har jeg brug for at forstå nu, og hvad vil jeg kunne gøre, når nettet er tilbage?',
  152853250: 'Luk øjnene og lyt til knappen. Kan du forudsige, hvad der sker med opskriften, hvis du aktiverer den?',
  2576491379: 'Følg fingeren fra startskærmen til hjertet og tilbage. Hvor mange skærme og dele af appen skal prøven få til at samarbejde?',

  // iben-blazor-lanterner
  2597773288: 'Tegn to pile mellem skyderen og C#-feltet. Prøv hver løsning, både når koden dæmper lyset, og når en elev skruer op.',
  460711633: 'Jeg skriver tre bogstaver uden at røre musen eller forlade feltet. Hvilken hændelse kan nå at melde alle tre ændringer?',
  606784037: 'Forestil dig to kort af samme type med hver sin overskrift. Hvordan får Blazor at vide, hvilken værdi udefra det må sætte på hvert kort?',
  1409620572: 'Følg lanternens nummer fra klikket op til den komponent, der ejer valget. Hvilken mulighed sender en besked hele vejen?',
  1765390905: 'Min blå lanterne flytter fra plads to til plads tre. Hvad har stadig samme værdi, så min halvskrevne tekst kan følge med den?',
  658136654: 'Når browseren har modtaget den første HTML, skal et nyt klik stadig kunne nå koden. Hvad bestemmer, om komponenten kan reagere på det?',

  // uptimedaddy-fra-alarm-til-drift
  1151944594: 'På mit stopur er begge tider i millisekunder. Divider den nye tid med den sædvanlige. Hvilken enhed har det tal, du får?',
  1159756494: 'Skriv kun det i vagtbogen, som denne ene måling kan bevise. Ved du noget om andre adresser eller om årsagen bag svaret?',
  1743085055: 'Jeg lægger en lineal langs loggen. Tjek hele rækken fra venstre mod højre, også tidszonen og handlingen foran stien.',
  4141345637: 'Forestil dig, at begge forsøg faldt i samme sekund. Hvilket kendetegn kan følge et enkelt kald, selv når det skifter tjeneste?',
  3930884034: 'Tegn en time som 60 små felter og streg de utilgængelige minutter ud. Del de resterende felter med hele striben, før du regner om til procent.',
  3055487719: 'Jeg vil gerne drikke kaffen varm. Hvad kan vise, at en kunde igen kan gennemføre sit køb, og at næste kunde også får en god oplevelse?',

  // knud-fra-terminal-til-drift
  3476500334: 'Jeg står i /tmp med kolde fødder. Mit hjem ligger et andet sted end Leas. Se efter et mål, der følger brugeren. Hvordan tjekker jeg adressen bagefter?',
  1436533829: 'Jeg skriver nye tal nederst i målebogen. To af kommandoerne kan vælge et bestemt antal linjer. Hvilken ende af bogen starter de i?',
  3708345731: 'Jeg har tre linjer med 99, 990 og 199 i sidste felt. Dollartegnet markerer linjens slutning. Prøv mønstret med kommaet på hver linje.',
  3337095730: 'Før Lea når min målebog, skal hun gennem igloens dør. Del tegnene efter d i tre grupper for ejer, gruppe og øvrige. Hvad må gæsterne?',
  2181456398: 'Når jeg går fra køkkenet til værkstedet, betyder »her« noget nyt. Hvilket »her« henviser punktummet i ./ til, når tjenesten starter?',
  1179085557: 'NOOT NOOT! Jeg sætter et mærke efter sidste måling, før jeg genstarter. Hvad kan vise mig, at det næste tal faktisk stammer fra den nye start?',
};
