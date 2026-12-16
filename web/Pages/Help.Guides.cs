namespace Mercantec.Tech.Web.Pages;

public partial class Help
{
    private enum Audience { Guest, Student, Teacher, Preview }
    private sealed record Topic(string Name, string Icon, params Guide[] Guides);
    private sealed record Guide(string Id, string Question, string Answer, string Href, string Link, string Keywords = "");

    private static readonly Topic ExploreLup = new("Udforsk LUP", "search",
        new("soeg", "Hvordan søger jeg på tværs af LUP?",
            "Vælg »Søg« i toppen. Skriv fx et fag, navnet på et projekt eller titlen på en side. Vælg et resultat for at åbne det direkte.",
            "/search", "Søg i LUP", "find materiale søgefelt lup"),
        new("fag", "Hvor finder jeg materialer til et bestemt fag?",
            "Åbn »Oversigt«, og vælg »Fag og emner«. Vælg et fag, eller åbn et af de viste emner direkte. Du kan også søge efter emnet i toppen af oversigten.",
            "/library?category=subjects", "Find fag og emner", "undervisning undervisningsmaterialer"),
        new("planer", "Hvor finder jeg undervisningsplanerne?",
            "Åbn »Oversigt«, vælg »Forløb« og derefter »Samlet planoversigt«. Vælg en plan for at se, hvilke fag og emner der hører til forløbet.",
            "/courses/template", "Se undervisningsplaner", "pensum forløbsplan fag hovedforløb"),
        new("projekter", "Hvor kan jeg se eksempler på projekter?",
            "Vælg »Projekter« i hovedmenuen. Åbn et projekt for at læse om idéen og finde kildekoden, hvis den er delt.",
            "/projects", "Udforsk projekter", "github eksempler inspiration"),
        new("badges", "Hvad skal jeg gøre for at få et badge?",
            "Vælg »Badgekrav« under »Oversigt«. Åbn et badge for at se kravene. Nogle badges får du automatisk, mens andre kræver godkendelse fra en underviser.",
            "/badges", "Se badges og krav", "badges emblemer niveauer"));

    private static readonly Guide Mcp = new("mcp", "Hvordan forbinder jeg Codex eller Claude til en notesbog?",
        "Åbn MCP-guiden, og vælg den klient, du bruger. Følg vejledningen til at forbinde din Mercantec-konto og arbejde med kladder i undervisningen.",
        "/mcp-guide", "Åbn MCP-guiden", "underviser ai integration");
    private static readonly Guide Alerts = new("notifikationer", "Hvad viser klokken i toppen?",
        "Tryk på klokken for at se nye beskeder og opgaver. Vælg »Se alle notifikationer«, og åbn en besked for at gå videre til det, den handler om.",
        "/notifications", "Se alle notifikationer", "beskeder klokke påmindelser");
    private static readonly Guide StudentDay = new("min-dag", "Hvor ser jeg min kalender og mine frister?",
        "Åbn din avatarmenu, og vælg »Min kalender«. Brug »Vis hold« til at vælge hold. Under »Kommende questfrister« kan du åbne en opgave direkte.",
        "/student/calendar", "Åbn min kalender", "skema deadline dato tid afleveringsfrist");
    private static readonly Guide StudentMaterials = new("materialer", "Hvor ligger holdets sider og filer?",
        "Gå til »Mine hold«, og vælg »Åbn hold«. Under »Undervisning« finder du siderne til forløbet. Vælg »Materialer« for at hente holdets filer.",
        "/courses", "Åbn Mine hold", "lektion undervisningsmateriale pdf download");
    private static readonly Guide Shortcuts = new("tastatur", "Hvilke genveje kan jeg bruge i en notesbog?",
        "Tryk F1 i notesbogen for at se genvejene. Brug Ctrl + P til at finde en side og Enter til at åbne første resultat. På Mac bruger du Cmd i stedet for Ctrl.",
        "/notes", "Åbn Notesbøger", "tastaturgenveje keyboard shortcut");
    private static readonly Guide Slides = new("slides", "Hvor finder jeg slides til et fag?",
        "Vælg »Slides« i hovedmenuen. Søg efter emnet, eller filtrér på fag og hovedforløb. Vælg præsentationen for at åbne den.",
        "/slides", "Find slides", "præsentationer oplæg diasshow");

    private static readonly Topic Practical = new("Praktisk information", "map",
        new("lokaler", "Hvor finder jeg mit lokale i Datahouse?",
            "Åbn kortet, og vælg den etage, hvor du skal have undervisning. På siden finder du også et link til lokaleskemaet.",
            "/info#lokaler", "Se kort og lokaleskema", "vejvisning klasselokale grupperum"),
        new("parkering", "Hvor kan jeg parkere?",
            "Datahouse ligger på H.C. Andersens Vej 9 i Viborg. Under »Parkering« er der separate kort for elever og for gæster og ansatte.",
            "/info#find-vej", "Find vej og parkering", "adresse bil transport"),
        new("studiekort", "Hvordan får jeg mit digitale studiekort?",
            "Hent My Education til din telefon. Log ind med dit elev-id fra din EDU-mail og din skoleadgangskode. Du finder links til både iPhone og Android i vejledningen.",
            "/info#studiekort", "Se vejledning til studiekort", "app github student developer pack"),
        new("fremmoede", "Hvad betyder farverne i mit skema?",
            "Grøn angiver fysisk fremmøde, blå angiver onlineoplæg, og gul angiver selvstændigt arbejde. Følg altid beskederne fra dit hold.",
            "/info#fremmoede", "Læs om fremmøde og fravær", "fravær online farvekoder"),
        new("platforme", "Hvor finder jeg skolens andre platforme?",
            "Under »Digitale platforme« kan du se, hvad skolens værktøjer bruges til, og finde links til dem.",
            "/info#platforme", "Find digitale platforme", "lectio teams learnspace"),
        new("spoergsmaal", "Hvordan stiller jeg et spørgsmål til underviserne?",
            "Log ind, og skriv under »Spørgsmål og svar«. Vælg »Send spørgsmål«. Dit spørgsmål bliver synligt for alle sammen med svaret, så undlad personlige oplysninger.",
            "/info#qa", "Se spørgsmål og svar", "kontakt support hjælp faq"));

    private static readonly Topic Account = new("Profil og indstillinger", "sliders",
        new("profil", "Hvordan ændrer jeg mit profilfoto?",
            "Åbn avatarmenuen, vælg »Min profil«, og gå til »Profilfoto«. Her kan du vælge det billede, der vises på din profil.",
            "/profile#profilfoto", "Gå til profilfoto", "billede foto avatar"),
        new("tema", "Hvordan skifter jeg til mørkt tema?",
            "Vælg »Tema« i toppen af LUP, eller gå til »Indstillinger« på din profil. Her kan du skifte mellem mørk og lys visning og de andre temaer.",
            "/profile#indstillinger", "Åbn tema og udseende", "dark mode farver design"),
        new("konto", "Hvordan tjekker jeg, hvilken konto jeg bruger?",
            "Åbn »Min profil«, og vælg »Konto«. Tjek din e-mail og loginmetode, hvis dine hold eller noter mangler.",
            "/profile#konto", "Åbn min konto", "login log ind log ud mail adgang"),
        new("rettigheder", "Hvor kan jeg se mine oplysninger?",
            "Gå til »Mine rettigheder« for at hente de oplysninger, LUP har gemt om dig, eller sende en anmodning om sletning.",
            "/rights", "Åbn Mine rettigheder", "privatliv data gdpr slet eksport"));

    private static readonly Topic GuestStart = new("Kom godt i gang", "home",
        new("uden-login", "Hvad kan jeg se uden at logge ind?",
            "Åbn »Oversigt« for at udforske fag, undervisningsplaner, projekter og badges. Dine egne hold, opgaver og notesbøger bliver tilgængelige, når du logger ind.",
            "/library", "Åbn Oversigt", "gæst offentlig elev underviser login kalender"),
        new("login", "Hvordan kommer jeg ind på mit hold?",
            "Vælg »Log ind« og brug din Mercantec-konto. Vælg derefter »Mine hold«. Hvis holdet mangler, så tjek din konto og bed din underviser om at tilføje dig.",
            "/login", "Log ind", "skolelogin hold opgaver konto"),
        new("om-lup", "Hvad er LUP?",
            "LUP er Mercantecs lokale undervisningsplatform. Den samler hold, undervisningsmaterialer, afleveringer og noter ét sted.",
            "/sources", "Læs om LUP", "platformen mercantec"),
        new("privatliv", "Hvad bruger LUP mine oplysninger til?",
            "På privatlivssiden kan du se, hvilke oplysninger LUP bruger, og hvordan du får indsigt i dine data.",
            "/privacy", "Læs om privatliv", "gdpr rettigheder data"), Mcp);

    private static readonly Topic StudentStart = new("Kom godt i gang", "home",
        new("mit-hold", "Hvorfor kan jeg ikke se mit hold?",
            "Tjek »Arkiv« under »Mine hold«. Hvis holdet også mangler dér, så tjek din konto under »Min profil« og bed din underviser om at tilføje dig.",
            "/courses", "Åbn Mine hold", "hold mangler klasse tilføjet adgang"),
        new("aflevering", "Hvordan afleverer jeg en opgave?",
            "Vælg dit hold, og tryk på »Åbn quest og aflevering« ved opgaven. Vælg »Start aflevering«, og skriv dit svar eller vælg »Tilføj filer«. Tryk på »Aflevér«, og se efter kvitteringen med tidspunkt og version.",
            "/afleveringer", "Åbn quests og afleveringer", "opgaver aflevere upload fil sende kvittering"),
        StudentDay,
        new("lectio", "Hvordan kobler jeg min Lectio-profil til LUP?",
            "Åbn »Lectio« her i LUP. Vælg din profil, hvis du ser flere forslag, og tryk på »Kobl min profil«. Mangler din profil, så bed din underviser om hjælp. Vælg derefter »Tjek igen« for at se din klasse, VUF og studieplan.",
            "/lectio", "Åbn Lectio", "forbind navn profil mangler vuf status studieplan"),
        Alerts,
        new("overblik", "Hvordan vender jeg tilbage til mit overblik?",
            "Tryk på LUP-logoet øverst til venstre for at se dine hold og genveje. På telefonen finder du hovedmenuen under »Menu«.",
            "/student", "Gå til mit overblik", "forside dashboard navigation mobil"));

    private static readonly Topic StudentWork = new("Hold og opgaver", "target",
        StudentMaterials,
        new("kladde", "Hvad er forskellen på en kladde og en aflevering?",
            "»Gem kladde« gemmer dit arbejde, så du kan fortsætte senere. Din underviser får først en afleveret version, når du vælger »Aflevér«.",
            "/afleveringer", "Fortsæt med din opgave", "gemme aflevering kladder"),
        new("gruppe", "Hvordan afleverer vi som gruppe?",
            "Åbn opgaven, og vælg jeres gruppe under »Aflevér som«. Én elev afleverer for hele gruppen. Spørg din underviser, hvis du mangler på gruppens liste.",
            "/afleveringer", "Åbn jeres opgave", "gruppeaflevering fælles grupper"),
        new("feedback", "Hvor finder jeg feedback på en aflevering?",
            "Åbn din afleverede version, og læs »Feedback fra din underviser«. Skal du rette noget, så opdatér dit svar, og vælg »Aflevér igen«.",
            "/afleveringer", "Se mine afleveringer", "rettelser kommentar bedømmelse godkendt"),
        new("mine-projekter", "Hvor finder jeg min gruppes projekt?",
            "Vælg »Mine projekter« i avatarmenuen og derefter »Åbn projekt«. Vælger du »Projekter« i hovedmenuen, kommer du til det offentlige projektkatalog.",
            "/projects/mine", "Åbn Mine projekter", "projektgruppe gruppeprojekt projekter"),
        new("valgfag", "Hvordan tilmelder jeg mig et valgfag?",
            "Aftal fag og tidspunkt med din mester eller arbejdsgiver. Under »Aktuelle hold« vælger du »Tilmeld mig«, bekræfter aftalen og vælger »Bekræft tilmelding«. Tjek derefter »Mine tilmeldinger«.",
            "/valgfag?vis=aktuelle", "Se aktuelle valgfag", "tilmelding valgfrie fag"),
        new("github", "Hvordan kobler jeg GitHub til min profil?",
            "Åbn GitHub på din profil, og vælg »Tilknyt GitHub-konto«. Når kontoen er tilknyttet, kan du finde »Mine opgaverepositories« samme sted.",
            "/profile#github", "Åbn GitHub på min profil", "repositories kode repo"));

    private static readonly Topic StudentNotes = new("Noter og logbog", "book",
        new("note", "Hvordan opretter jeg en note?",
            "Åbn »Notesbøger«, vælg »Mine og delte« og derefter »Min notesbog«. Vælg »Ny note«, giv den en titel, og tryk på »Opret«.",
            "/notebook", "Åbn min notesbog", "skrive noter huske"),
        new("deling", "Hvem kan læse mine noter?",
            "Alle undervisere kan læse og kommentere i din elevnotesbog. Du bestemmer, hvem du ellers deler med. Åbn en note, og vælg »Del« for at give andre læseadgang.",
            "/notebook", "Åbn min notesbog", "privat dele deling rettigheder elevnotesbog adgang"),
        new("logbog", "Hvor skriver jeg logbog?",
            "Vælg »Skriv logbog« på dit overblik. Brug logbogen til at beskrive, hvad du arbejdede med, hvad du lærte, og hvad du vil prøve næste gang.",
            "/journal", "Skriv logbog", "journal dagbog refleksion"),
        Shortcuts, Slides);

    private static readonly Topic TeacherStart = new("Kom godt i gang", "home",
        new("nyt-hold", "Hvordan opretter jeg et hold?",
            "Vælg »Nyt hold« under »Mine hold«. Vælg »Manuelt« eller »Fra Lectio«, og følg guiden til undervisningsplan, elever og grupper.",
            "/courses", "Åbn Mine hold", "oprette klasse tilføj import"),
        new("planlaegning", "Hvordan planlægger jeg undervisning i kalenderen?",
            "Åbn »Min kalender«, og vælg »Planlæg aktivitet«. Angiv hold, titel og tidspunkt, og vælg »Gem aktivitet«. Slå »Vis Outlook« til for at se dine egne aftaler.",
            "/teacher/planner", "Åbn min kalender", "skema outlook kalender møde frister"),
        new("lectio", "Hvordan hjælper jeg en elev med at koble Lectio?",
            "Vælg »Kobling« i Lectio. Find eleven på elevlisten og den tilhørende bruger på navnet eller mailadressen. Kontrollér begge valg, og tryk på »Kobl Auth ↔ Lectio«. Bed eleven vælge »Tjek igen«.",
            "/lectio", "Åbn Lectio", "tilknytning profil mangler klasse vuf studieplan"),
        new("vaerktoejer", "Hvor finder jeg mine underviserværktøjer?",
            "Åbn avatarmenuen, og vælg »Underviserværktøjer«. Her finder du genveje til hold og opfølgning. Under »Rundvisning i LUP« kan du også se elevguiden på dine egne sider.",
            "/teacher/tools", "Åbn Underviserværktøjer", "onboarding elevvisning rundvisning"),
        new("opdateringer", "Hvad er nyt i LUP?",
            "Åbn avatarmenuen, og vælg »Nyt i LUP«. Her finder du beskrivelser, skærmbilleder og genveje til de seneste ændringer.",
            "/teacher/updates", "Se Nyt i LUP", "nyheder ændringer opdateringer"),
        new("overblik", "Hvordan kommer jeg tilbage til mit overblik?",
            "Vælg LUP-logoet øverst til venstre. Herfra kan du åbne dine hold og følge op på undervisningen.",
            "/teacher", "Gå til mit overblik", "forside dashboard navigation mobil"));

    private static readonly Topic TeacherWork = new("Hold og opgaver", "people",
        new("side", "Hvordan udgiver jeg en side på et hold?",
            "Vælg »Åbn hold«, »Undervisning« og »Ny side«. Skriv en titel, og vælg »Opret og åbn side«. Når indholdet er klar, vælger du »Udgiv«. Efter senere ændringer vælger du »Opdatér«.",
            "/courses", "Åbn Mine hold", "sider kladde udgivelse materialer"),
        new("quest", "Hvordan opretter jeg en quest?",
            "Gå til »Opgaver« på holdet, og vælg »Opret quest«. Vælg modtagere, markér »Udgiv til modtagerne«, og vælg »Gem quest«.",
            "/courses", "Vælg et hold", "opgave opgaver afleveringer grupper tildele udgive"),
        new("vurdering", "Hvordan giver jeg feedback på en aflevering?",
            "Åbn notifikationen om afleveringer. Vælg »Giv feedback« ved elevens navn, skriv din kommentar, og vælg »Gem feedback«. Du kan også gå via holdets »Opgaver« og »Til vurdering«.",
            "/notifications", "Find afleveringer til vurdering", "klokke bedømmelse rette opgaver opfølgning"),
        new("elevvisning", "Hvordan ser jeg det samme som eleven?",
            "Åbn et hold, og vælg »Se som elev« for at tjekke det udgivne indhold. Åbn avatarmenuen, og vælg »Afslut elev-visning« for at vende tilbage.",
            "/courses", "Vælg et hold", "elevvisning forhåndsvisning preview"),
        Alerts, Slides);

    private static readonly Topic TeacherNotes = new("Notesbøger", "book",
        new("ny-notesbog", "Hvordan opretter jeg en notesbog til et hold?",
            "Åbn »Notesbøger«, og vælg »Ny notesbog«. Skriv en titel, vælg et hold under »Tilhørsforhold«, og vælg »Opret«.",
            "/notes", "Åbn Notesbøger", "teori noter holdnotesbog"),
        new("elevnoter", "Hvordan læser og kommenterer jeg elevens noter?",
            "Find eleven under »Elevnotesbøger«, og vælg »Søg og opdatér«. Åbn elevens notesbog og den relevante side. Vælg »Kommentarer«, skriv din besked, og vælg »Tilføj kommentar«. Eleven skal selv have åbnet notesbogen først.",
            "/teacher/notebooks", "Åbn Elevnotesbøger", "logbog elevnoter feedback"),
        Shortcuts, Mcp);

    private static readonly Topic PreviewStart = new("Kom godt i gang", "home",
        StudentMaterials, StudentDay, Alerts,
        new("afslut", "Hvordan afslutter jeg elevvisningen?",
            "Åbn avatarmenuen, og vælg »Afslut elev-visning« for at vende tilbage til din egen konto.",
            "/student", "Se elevens overblik", "preview se som elev"));

    private static Topic[] TopicsFor(Audience audience) => audience switch
    {
        Audience.Teacher => [TeacherStart, TeacherWork, TeacherNotes, ExploreLup, Account, Practical],
        Audience.Student => [StudentStart, StudentWork, StudentNotes, ExploreLup, Account, Practical],
        Audience.Preview => [PreviewStart, ExploreLup, Practical],
        _ => [GuestStart, ExploreLup, Practical]
    };
}
