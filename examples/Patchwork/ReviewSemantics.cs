namespace Masrah.Examples;

// Input and rendering use the same regions with and without a semantic consumer.
public sealed partial class Patchwork
{
    partial void DescribeDesk(Frame frame)
    {
        if (frame.Semantics is not { } tree) return;
        if (CapturesInput)
        {
            tree.Describe(pane, Role.Dialog, editing.ToString(), Sensitive ? SemanticState.Sensitive : 0);
            return;
        }
        tree.Describe(Commits, Role.List, "Commit history");
        tree.Describe(Files, Role.Table, "Changed files");
        tree.Describe(Diff, Role.Document, "Unified patch");
        tree.Add("review-actions", Role.Group, "Review actions", frame.Bounds.Row(frame.Bounds.Height - 2));
    }
    partial void DescribeRevision(Frame frame, Revision revision, Rect row, int index, bool selected, bool done)
    {
        if (CapturesInput || frame.Semantics is not { } tree) return;
        var id = "commit:" + revision.Id;
        tree.Add(id, Role.ListItem, revision.Title, row, selected ? SemanticState.Selected : 0,
            SemanticAction.Select | SemanticAction.Click, Commits, Commits, index, description: revision.Author);
        tree.Add(id + "/reviewed", Role.Checkbox, "Reviewed", new(row.X, row.Y, 1, 1), done ? SemanticState.Checked : 0,
            SemanticAction.Toggle | SemanticAction.Click, id, Commits, ReviewBase + index);
    }
    partial void DescribeFile(Frame frame, ChangedFile change, Rect row, int index)
    {
        if (CapturesInput || frame.Semantics is not { } tree) return;
        var id = $"file:{index}";
        var path = DisplayText.Sanitize(change.Path);
        tree.Add(id, Role.Row, path, row, index == file ? SemanticState.Selected : 0, SemanticAction.Click | SemanticAction.Select, Files, Files, index);
        tree.Add(id + "/path", Role.Cell, path, row, actions: SemanticAction.Click, parentId: id, controlId: Files, index: index,
            description: change.Binary ? "Binary" : $"{change.Added} additions, {change.Removed} deletions");
    }
    partial void DescribeButton(Frame frame, Rect chip, string focus, int index)
    {
        if (CapturesInput || frame.Semantics is not { } tree) return;
        var command = commands.Commands[index];
        tree.Add("action:" + command.Id, Role.Button, command.Label, chip, command.CanExecute ? 0 : SemanticState.Disabled,
            SemanticAction.Click, "review-actions", focus, ActionBase + index);
    }
}
