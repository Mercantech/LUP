namespace Mercantec.Tech.Contracts;

public sealed record OnboardingStepDto(string Title, string Text, string? Stop = null);
public sealed record DismissOnboardingRequest(Guid ExpectedSubject);
