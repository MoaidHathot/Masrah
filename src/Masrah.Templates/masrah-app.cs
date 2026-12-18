using Masrah;

var form = Form.Create("Profile").Text("name", "Name", required: true).Confirm("news", "Subscribe").SubmitButton("Save");
var status = "Tab move   Enter save   Esc exit";
form.Submitted += data => status = $"Saved {data.Text("name")}";
return await Starter.Run(args, f => { f.Center(form); f.Text(f.Bounds.Row(f.Bounds.Height - 1), status); });
