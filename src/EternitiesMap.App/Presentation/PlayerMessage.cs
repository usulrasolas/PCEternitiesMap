namespace EternitiesMap.App.Presentation;

public enum MessageKind { Info, Warning, MustAcknowledge }

public sealed record PlayerMessage(string Text, MessageKind Kind)
{
    public bool IsWarning => Kind == MessageKind.Warning;
}
