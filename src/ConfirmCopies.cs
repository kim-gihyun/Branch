using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Input;

public partial class ConfirmCopies : Window
{
    internal ConfirmCopies(Main owner, BatchPlan plan)
    {
        InitializeComponent();
        Owner = owner; FontFamily = owner.FontFamily; FontSize = owner.FontSize;
        Resources.MergedDictionaries.Add(owner.Resources);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 32);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 36);
        Manifest.ItemsSource = plan.Lines;
        string n = plan.Files.Length.ToString("N0"), groups = plan.Keepers.Length.ToString("N0");
        Totals.Text = $"Recycle {n}  ·  Keep {groups}  ·  {Entry.Format(plan.Bytes)} on disk";
        Explanation.Text = "Each group starts with a protected copy. Branch will recheck every listed file before recycling." +
            (plan.RemainingExtras > 0 ? $" Unselected extras left in place: {plan.RemainingExtras:N0}." : "");
        Approve.Content = plan.Files.Length == 1 ? "Recycle 1 file" : $"Recycle {n} files";
        Approve.Click += (_, _) => DialogResult = true;
        Loaded += (_, _) => Keyboard.Focus(CancelChoice);
    }
}
