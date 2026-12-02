namespace YoNoid.Render;

/// <summary>
/// N16 step 2: work-in-progress features are built only in the private repository (<c>Labs.props</c>, constant
/// <c>YONOID_LABS</c>); public builds leave their code out and their options off. Now: Smooth art (decision 0009).
/// </summary>
public static class Labs
{
#if YONOID_LABS
    public const bool Enabled = true;
#else
    public const bool Enabled = false;
#endif
}
