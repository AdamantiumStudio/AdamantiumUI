using Adamantium.Core.Reflection;

namespace Adamantium.UI.Core.RoutedEvents;

internal sealed class ClassHandlerTable
{
    private readonly ClassEventSubscription[] all;
    private readonly TypeCache<ClassEventSubscription[]> byType = new();
    // Cached, so that asking - on every raise - makes no delegate.
    private readonly Func<Type, ClassEventSubscription[]> select;

    public ClassHandlerTable(ClassEventSubscription[] all)
    {
        this.all = all;
        select = Select;
    }

    public ClassEventSubscription[] All => all;

    public ClassEventSubscription[] For(Type type) => byType.GetOrAdd(type, select);

    private ClassEventSubscription[] Select(Type type)
    {
        List<ClassEventSubscription> selected = [];
        foreach (var subscription in all)
        {
            if (subscription.TargetType.IsAssignableFrom(type))
            {
                selected.Add(subscription);
            }
        }

        return [.. selected];
    }
}
