using Masrah;

var samples = Chart.Bars([.4, .8, .7, .2, .6, .9, .4]);
var events = new VirtualList("log", 100000, (f, row, i, _) => f.Text(row, $"Event {i + 1}"));
return await Starter.Run(args, f =>
{
    var body = f.Panel("Activity  /  arrows scroll    Esc exit");
    f.Widget(samples, body.Row(0, 8));
    f.Widget(events, body.Below(9));
});
