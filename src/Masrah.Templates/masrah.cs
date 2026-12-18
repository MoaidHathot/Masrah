using Masrah;

var greeting = Panel.Rounded(Stack.Vertical(BigText.Create("HELLO").Shimmer(), Text.Create("Esc to exit")));
return await Starter.Run(args, f => f.Center(greeting));
