// Ét billede pr. klik. Koden i index.html er udgangspunktet for hvert eksempel.
window.ibenSteps = {
  "lyset": [
    {"lines":"6","direction":"","value":30,"event":""},
    {"lines":"2","direction":"in","value":80,"event":"oninput","shown":30},
    {"lines":"2 3","direction":"out","value":80,"event":"Ny visning"}
  ],
  "razor": [
    {"lines":"3 4","direction":"","typed":"Iben","value":"Iben","event":"Startværdi","mode":"greeting"},
    {"lines":"4","direction":"","typed":"Iben","value":"Iben","event":"C# læser feltet","mode":"greeting"},
    {"lines":"1","direction":"out","typed":"Iben","value":"Iben","event":"Første visning","mode":"greeting"}
  ],
  "interaktiv": [
    {"lines":"4","direction":"","big":"Statisk HTML","body":"Knappen er synlig. En statisk komponent håndterer ikke selv klikket i C#."},
    {"lines":"2 4 8","direction":"in","big":"Interaktiv","body":"Blazor forbinder browserens klik med metoden Daemp."},
    {"lines":"2","direction":"","big":"Også lokalt","body":"Hvis hele appen allerede er interaktiv, kan du ofte udelade direktivet på siden."}
  ],
  "retninger": [
    {"lines":"","direction":"out","nodes":["C#|navn","Visning|Hej Iben"],"detail":"@navn læser feltet under en rendering."},
    {"lines":"","direction":"in","nodes":["C#|Daemp()","Hændelse|Klik på Dæmp"],"detail":"@onclick tilmelder en metode til en hændelse."},
    {"lines":"","direction":"both","nodes":["C#|navn","Tekstfelt|Iben"],"detail":"@bind forbinder en værdi og en ændringshændelse."}
  ],
  "envejsbinding": [
    {"lines":"1 2","direction":"out","typed":"Iben","value":"Iben","event":"Fra C# til siden"},
    {"lines":"1","direction":"","typed":"Liv","value":"Iben","event":"Brugeren skriver","focus":true},
    {"lines":"2 5","direction":"","typed":"Liv","value":"Iben","event":"Fokus flytter"}
  ],
  "haendelse": [
    {"lines":"1","direction":"","typed":"Liv","value":"Iben","event":"Før Tab","focus":true},
    {"lines":"6 7","direction":"in","typed":"Liv","value":"Liv","event":"onchange","shown":"Iben"},
    {"lines":"2","direction":"out","typed":"Liv","value":"Liv","event":"Ny visning"}
  ],
  "tovejsbinding": [
    {"lines":"","direction":"","left":"<input value=\"@navn\"\n       @onchange=\"Laes\" />","right":"value læser fra C#.\nLaes skriver til C#.","rightSyntax":"text","a":"Manuel kobling","b":"To opgaver"},
    {"lines":"","direction":"out","left":"<input value=\"@navn\"\n       @onchange=\"Laes\" />","right":"<input @bind=\"navn\" />","a":"Med egen handler","b":"Med @bind"},
    {"lines":"","direction":"","left":"private string navn = \"Iben\";","right":"public string Navn { get; set; }\n    = \"Iben\";","leftSyntax":"csharp","rightSyntax":"csharp","a":"Et felt","b":"En egenskab"}
  ],
  "onchange": [
    {"lines":"1","direction":"out","typed":"Iben","value":"Iben","event":"Start"},
    {"lines":"1","direction":"","typed":"Ibena","value":"Iben","event":"input","focus":true},
    {"lines":"1 2","direction":"both","typed":"Ibena","value":"Ibena","event":"onchange"}
  ],
  "oninput": [
    {"lines":"2","direction":"out","typed":"Iben","value":"Iben","event":"Før indtastning"},
    {"lines":"1 2","direction":"both","typed":"Ibena","value":"Ibena","event":"oninput","focus":true},
    {"lines":"3","direction":"","typed":"Ibena","value":"Ibena","event":"Efter Tab"}
  ],
  "sammenlign": [
    {"lines":"","direction":"","typed":"Iben","first":"Iben","last":"Iben"},
    {"lines":"","direction":"in","typed":"Ibena","first":"Iben","last":"Ibena","focus":true},
    {"lines":"","direction":"out","typed":"Ibena","first":"Ibena","last":"Ibena"}
  ],
  "typer": [
    {"lines":"1","direction":""},
    {"lines":"2","direction":""},
    {"lines":"3","direction":""}
  ],
  "skyder": [
    {"lines":"1 4","direction":"out","value":30,"event":"Start"},
    {"lines":"2","direction":"in","value":55,"event":"oninput"},
    {"lines":"2 4","direction":"both","value":80,"event":"oninput"},
    {"lines":"2","direction":"","value":80,"event":"Efter trækket"}
  ],
  "onclick": [
    {"lines":"2","direction":"","value":80,"event":"Før klik","button":true},
    {"lines":"7","direction":"in","value":20,"event":"@onclick","shown":80,"slider":80,"button":true,"pressed":true},
    {"lines":"1 3","direction":"out","value":20,"event":"Ny visning","button":true}
  ],
  "checkbox": [
    {"lines":"1 5","direction":"out","value":true,"event":"Start","check":true},
    {"lines":"1","direction":"in","value":false,"event":"onchange","check":true},
    {"lines":"2","direction":"both","value":true,"event":"onchange","check":true}
  ],
  "select": [
    {"lines":"2 7","direction":"out","value":"amber"},
    {"lines":"2","direction":"","value":"amber"},
    {"lines":"3","direction":"in","value":"mint"}
  ],
  "konvertering": [
    {"lines":"1 5","direction":"","value":30,"event":"Før redigering","typed":"30"},
    {"lines":"1","direction":"","value":30,"event":"Under indtastning","typed":"8x","focus":true},
    {"lines":"1 5","direction":"out","value":30,"event":"Afvist","typed":"30"},
    {"lines":"1 5","direction":"in","value":140,"event":"Gyldigt heltal","typed":"140"}
  ],
  "get-set": [
    {"lines":"1 2","direction":"out","value":30,"event":"Læs","typed":"30"},
    {"lines":"2 6","direction":"in","value":30,"event":"SaetLys(140)","typed":"140"},
    {"lines":"7","direction":"out","value":100,"event":"Godkendt","typed":"100"}
  ],
  "after": [
    {"lines":"2","direction":"","typed":"Liv","value":"Iben","event":"Før Tab","receipt":"Ingen kvittering endnu","focus":true},
    {"lines":"1","direction":"in","typed":"Liv","value":"Liv","event":"Tildeling","receipt":"Ingen kvittering endnu"},
    {"lines":"2 6 7 8","direction":"out","typed":"Liv","value":"Liv","event":"Efter binding","receipt":"Navnet er bekræftet som Liv."}
  ],
  "valg": [
    {"lines":"","direction":"out","nodes":["Forslag|140","Metode|SaetLys","Felt|100"],"detail":"Brug @bind:get og @bind:set til at styre værdien."},
    {"lines":"","direction":"out","nodes":["Tekstfelt|Liv","Felt|navn","Bagefter|Kvittering"],"detail":"Brug @bind:after til arbejdet efter tildelingen."},
    {"lines":"","direction":"out","nodes":["Redigering|input","Felt|filter","Visning|Ny liste"],"detail":"Brug @bind:event=\"oninput\" til løbende opdatering."}
  ],
  "proev-selv": [
    {"lines":"","direction":"","value":30},
    {"lines":"","direction":"in","value":80},
    {"lines":"","direction":"out","value":80,"off":true},
    {"lines":"","direction":"out","value":80}
  ],
  "bind-value": [
    {"lines":"","direction":"","a":"HTML-element","b":"Blazor-komponent","left":"<input @bind=\"navn\" />","right":"<InputText @bind-Value=\"navn\" />"},
    {"lines":"","direction":"out","a":"Parameteren hedder Value","b":"Hvis parameteren hedder Lys","left":"<LysSkyder @bind-Value=\"lys\" />","right":"<Lampe @bind-Lys=\"lys\" />"},
    {"lines":"","direction":"","a":"InputNumber til et tal","b":"InputCheckbox til et flueben","left":"<InputNumber\n    @bind-Value=\"lys\" />","right":"<InputCheckbox\n    @bind-Value=\"taendt\" />"}
  ],
  "parameter": [
    {"lines":"1 5","direction":"out","value":30,"event":"Value = 30","button":true},
    {"lines":"2 6","direction":"out","value":20,"event":"Value = 20","button":true},
    {"lines":"1","direction":"","value":20,"event":"Ingen callback","slider":75,"button":true}
  ],
  "eventcallback": [
    {"lines":"1 2","direction":"out","big":"Value","body":"Forælderen leverer et heltal til skyderen."},
    {"lines":"4 5 6","direction":"","big":"ValueChanged","body":"EventCallback<int> sender ét heltal til den tilmeldte handler."},
    {"lines":"8 9","direction":"in","big":"SendLys(75)","body":"InvokeAsync kalder forælderens handler med 75 og giver os en Task."}
  ],
  "lysskyder": [
    {"lines":"2 3","direction":"out","value":30,"event":"Value","variable":"Value"},
    {"lines":"3 4 9","direction":"in","value":30,"event":"SendLys(75)","slider":75,"variable":"Value"},
    {"lines":"2","direction":"out","value":75,"event":"Value = 75","variable":"Value"}
  ],
  "udfold-binding": [
    {"lines":"","direction":"out","a":"Kort form","b":"Samme idé skrevet ud","left":"<LysSkyder\n    @bind-Value=\"lys\" />","right":"<LysSkyder Value=\"lys\"\n    ValueChanged=\"GemLys\" />\n\n@code {\n    private void GemLys(int tal)\n        => lys = tal;\n}"},
    {"lines":"","direction":"in","leftSyntax":"csharp","rightSyntax":"csharp","a":"Værdien går ned","b":"Et valg kommer tilbage","left":"Value=\"lys\"","right":"ValueChanged=\"GemLys\"\n\n// Når barnet sender 75\nGemLys(75);"}
  ],
  "hele-turen": [
    {"lines":"","direction":"out","nodes":["Forælder|lys = 30","Barn|Value = 30","Skyder|30 %"],"detail":"Forælderen ejer feltet. Barnet får en parameter."},
    {"lines":"","direction":"in","nodes":["Forælder|lys = 75","Barn|ValueChanged","Skyder|75 %"],"detail":"Hændelsen bevæger sig fra skyderen tilbage til C#."},
    {"lines":"","direction":"out","nodes":["Forælder|lys = 75","Barn|Value = 75","Skyder|75 %"],"detail":"Værdi ned, besked op, ny visning ned."}
  ],
  "editform": [
    {"lines":"1 3","direction":"in","big":"model.Navn","body":"InputText binder sin Value til egenskaben på objektet model."},
    {"lines":"2 4 5","direction":"","big":"Tomt navn","body":"ValidationMessage viser valideringsfejlen for netop Navn."},
    {"lines":"1 6","direction":"","big":"Gem hvor?","body":"Et klik på Gem er ikke i sig selv et kald til en database."}
  ],
  "to-handlere": [
    {"lines":"1","direction":"","big":"Find konflikten","body":"Tænk på den hændelse, som @bind vælger til et almindeligt tekstfelt."},
    {"lines":"1 2","direction":"","big":"Samme hændelse","body":"Hvis du blot vil gøre noget bagefter, så brug @bind:after."},
    {"lines":"2","direction":"out","big":"Ét ansvar","body":"Lad @bind opdatere feltet. Lad metoden skrive kvitteringen.","code":"<input @bind=\"navn\"\n       @bind:after=\"BekraeftNavn\" />"}
  ],
  "forkert-type": [
    {"lines":"1","direction":"","big":"Beskrivelse","body":"Find det sted, hvor en ny værdi skulle gemmes."},
    {"lines":"5","direction":"","big":"Kun læsning","body":"Bind skyderen til lys og vis den beregnede tekst separat."},
    {"lines":"1 2","direction":"out","big":"Kun ét tal","body":"Det er nok at gemme lys. Teksten kan dannes ud fra feltet.","code":"<input type=\"range\" @bind=\"lys\" />\n<output>@Beskrivelse</output>\n\n@code {\n    private int lys = 30;\n    private string Beskrivelse => $\"{lys} %\";\n}"}
  ],
  "navneskilt": [
    {"lines":"","direction":"","typed":"Iben","first":"Iben","last":"Iben"},
    {"lines":"","direction":"in","typed":"Liv","first":"Iben","last":"Liv","focus":true},
    {"lines":"","direction":"out","typed":"Liv","first":"Liv","last":"Liv"}
  ],
  "forudsig": [
    {"lines":"6 7 8","direction":"","value":80,"event":"Før klik","off":true,"puzzle":true},
    {"lines":"8 9","direction":"in","value":20,"event":"Dæmp","off":true,"puzzle":true},
    {"lines":"1 8","direction":"both","value":20,"event":"Tænd","puzzle":true}
  ],
  "opgave": [
    {"lines":"2 8","direction":"","big":"To krav","body":"Brug et enkelt C#-felt som fælles tilstand."},
    {"lines":"2","direction":"","big":"Undervejs","body":"Brug oninput, så tallet ændrer sig under trækket.","code":"<input type=\"range\" min=\"0\" max=\"100\"\n       @bind=\"lys\" @bind:event=\"oninput\" />\n<button @onclick=\"Nat\">Natlys</button>\n<output>@lys %</output>\n\n@code {\n    private int lys = 30;\n    private void Nat() => ____;\n}"},
    {"lines":"2 8","direction":"both","big":"Prøv begge veje","body":"Skyderen skriver til lys. Nat ændrer feltet fra C#.","code":"<input type=\"range\" min=\"0\" max=\"100\"\n       @bind=\"lys\" @bind:event=\"oninput\" />\n<button @onclick=\"Nat\">Natlys</button>\n<output>@lys %</output>\n\n@code {\n    private int lys = 30;\n    private void Nat() => lys = 10;\n}"}
  ],
  "husk": [
    {"lines":"1","direction":""},
    {"lines":"2","direction":""},
    {"lines":"3","direction":""}
  ]
};
