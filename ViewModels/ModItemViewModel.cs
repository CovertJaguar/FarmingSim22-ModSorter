using CommunityToolkit.Mvvm.ComponentModel;

namespace FS22ModSorter.ViewModels
{
    public partial class ModItemViewModel : ObservableObject
    {
        private readonly ModEntry _model;
        private readonly MainWindowViewModel _owner;
        private bool _updating;
        private System.DateTime _lastToggleUtc;

        // A rapid second click on the checkbox would otherwise undo the first action
        // (or land on a row that moved); within this window the first click wins.
        private static readonly System.TimeSpan ToggleDebounce = System.TimeSpan.FromMilliseconds(450);

        public ModItemViewModel(ModEntry model, MainWindowViewModel owner)
        {
            _model = model;
            _owner = owner;
        }

        public ModEntry Model { get { return _model; } }
        public string Title { get { return _model.Title; } }
        public string Subtitle { get { return _model.Subtitle; } }
        public string CategoryLabel { get { return _model.CategoryLabel; } }
        public string FileName { get { return _model.FileName; } }
        public bool InSave { get { return _model.InSave; } }

        public bool IsEnabled
        {
            get { return _model.Enabled; }
            set
            {
                if (_updating || value == _model.Enabled) return;

                if ((System.DateTime.UtcNow - _lastToggleUtc) < ToggleDebounce)
                {
                    // Ignore the trailing click of a double-click and put the box back.
                    RefreshEnabledVisual();
                    return;
                }

                _lastToggleUtc = System.DateTime.UtcNow;

                if (!value)
                {
                    // Disabling may affect dependent mods; the owner prompts and performs the move.
                    _ = _owner.DisableWithDependentsAsync(this);
                    return;
                }

                _updating = true;
                string message;
                bool moved = _owner.TrySetEnabled(_model, true, out message);
                _updating = false;

                if (!moved)
                {
                    RefreshEnabledVisual();
                    _owner.RequestRescan();
                }

                _owner.SetStatus(message);
                _owner.NotifyModStateChanged(_model);
                _owner.RefreshListSummary();
                _owner.RefreshAfterToggle();
                OnPropertyChanged(nameof(IsEnabled));
                OnPropertyChanged(nameof(Subtitle));
            }
        }

        /// <summary>Restores the checkbox after a cancelled prompt.</summary>
        public void RefreshEnabledVisual()
        {
            // The TwoWay binding cached "true" before the user unticked it and will not push the
            // unchanged value back. Flip the model flag momentarily so the binding sees a change.
            bool enabled = _model.Enabled;

            _model.Enabled = !enabled;
            OnPropertyChanged(nameof(IsEnabled));

            _model.Enabled = enabled;
            OnPropertyChanged(nameof(IsEnabled));
            OnPropertyChanged(nameof(Subtitle));
        }
    }
}
