namespace Mercantec.Tech.Contracts;

public sealed record MaalpindeCatalog(int RegelgrundlagsId, string IkraftTraedelsesdato, MaalpindeSubject[] Fag);
public sealed record MaalpindeSubject(string Kode, string Betegnelse, Maalpind[] Maalpinde);
public sealed record Maalpind(int Nummer, string Tekst);
public sealed record ImportGoals(int RegelgrundlagsId, string SubjectCode, int[] Numbers);
public sealed record ImportedGoal(int SourceVersion, string EffectiveDate, string SubjectCode, string SubjectName, int Number, string Text);
