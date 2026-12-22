namespace ScratchGround.Designer;

/// <summary>A button a shell adds to the Designer's top bar, such as the browser Designer's Commit.</summary>
/// <param name="Label">The button's text.</param>
/// <param name="Action">The interaction action the button sends. The shell handles it in its own activation hook
/// before passing other actions to <see cref="DesignerScene.Activate"/>.</param>
internal sealed record DesignerShellAction(string Label, string Action);
