using Masrah;

var greeting = Panel.Rounded(Stack.Vertical(
    BigText.Create("HELLO WORLD").Gradient(Rgb.Cyan, Rgb.Purple).Shimmer(),
    Text.Create("Welcome to Masrah!  /  Esc to exit").Bold(),
    Progress.Bar(0.75).Rainbow().Animated())).Glow().Padding(2);

return await Stage.RunAsync(frame => frame.Center(greeting));
