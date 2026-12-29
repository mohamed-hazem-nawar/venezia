using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace VeneziaSales.ViewModels;

public partial class FieldVM : ObservableObject
{
    public string Label { get; set; } = "";
    [ObservableProperty] private string _value = "";
}

public class RecordFormViewModel : ViewModelBase
{
    public string Title { get; set; } = "";
    public ObservableCollection<FieldVM> Fields { get; } = new();

    public RecordFormViewModel() { }

    public RecordFormViewModel(string title, IEnumerable<string> labels)
    {
        Title = title;
        foreach (var l in labels) Fields.Add(new FieldVM { Label = l });
    }

    public string[] Values()
    {
        var v = new string[Fields.Count];
        for (int i = 0; i < Fields.Count; i++) v[i] = Fields[i].Value?.Trim() ?? "";
        return v;
    }
}
