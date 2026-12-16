using System;
using System.Collections.Generic;
using Deucarian.CoreState;
using Deucarian.ObjectSelection;

namespace Deucarian.ObjectSelection.CoreStateIntegration
{
    /// <summary>
    /// Synchronizes Object Selection and Core State selection services by shared key.
    /// </summary>
    /// <typeparam name="TKey">The stable selection key type shared by both services.</typeparam>
    /// <typeparam name="T">The Core State item type.</typeparam>
    public sealed class ObjectSelectionCoreStateIntegration<TKey, T> : IDisposable
    {
        private readonly IObjectSelectionCommands<TKey> _commands;
        private readonly ISelectionService<TKey, T> _coreSelection;
        private bool _isBound;
        private bool _isSyncing;

        /// <summary>
        /// Creates and immediately binds an integration between Object Selection and Core State.
        /// </summary>
        /// <param name="objectSelection">The world/object selection service.</param>
        /// <param name="coreSelection">The Core State data selection service.</param>
        public ObjectSelectionCoreStateIntegration(
            ObjectSelectionService<TKey> objectSelection,
            ISelectionService<TKey, T> coreSelection)
            : this(objectSelection, coreSelection, true)
        {
        }

        /// <summary>
        /// Creates an integration between Object Selection and Core State.
        /// </summary>
        /// <param name="objectSelection">The world/object selection service.</param>
        /// <param name="coreSelection">The Core State data selection service.</param>
        /// <param name="bindImmediately">When true, subscribes to both selection services immediately.</param>
        public ObjectSelectionCoreStateIntegration(
            ObjectSelectionService<TKey> objectSelection,
            ISelectionService<TKey, T> coreSelection,
            bool bindImmediately)
            : this(objectSelection, objectSelection, coreSelection, bindImmediately)
        {
            ObjectSelection = objectSelection;
        }

        /// <summary>
        /// Connects a read/event source and commands for the same world selection owner
        /// to an independent data selection. A rejected key clears only the receiving side.
        /// </summary>
        public ObjectSelectionCoreStateIntegration(
            IReadOnlyObjectSelection<TKey> objectSelection,
            IObjectSelectionCommands<TKey> commands,
            ISelectionService<TKey, T> coreSelection,
            bool bindImmediately = true)
        {
            Selection = objectSelection ?? throw new ArgumentNullException(nameof(objectSelection));
            _commands = commands ?? throw new ArgumentNullException(nameof(commands));
            _coreSelection = coreSelection ?? throw new ArgumentNullException(nameof(coreSelection));

            if (bindImmediately)
            {
                Bind();
            }
        }

        /// <summary>World selection state and change events for every implementation.</summary>
        public IReadOnlyObjectSelection<TKey> Selection { get; }

        /// <summary>The legacy concrete service, or null when composed through contracts.</summary>
        public ObjectSelectionService<TKey> ObjectSelection { get; }

        /// <summary>
        /// Gets the Core State selection service synchronized by this integration.
        /// </summary>
        public ISelectionService<TKey, T> CoreSelection
        {
            get { return _coreSelection; }
        }

        /// <summary>
        /// Gets whether the integration is currently subscribed to both services.
        /// </summary>
        public bool IsBound
        {
            get { return _isBound; }
        }

        /// <summary>
        /// Subscribes to both selection services.
        /// </summary>
        public void Bind()
        {
            if (_isBound)
            {
                return;
            }

            Selection.SelectionChanged += OnObjectSelectionChanged;
            _coreSelection.SelectionChanged += OnCoreSelectionChanged;
            _isBound = true;
        }

        /// <summary>
        /// Unsubscribes from both selection services.
        /// </summary>
        public void Unbind()
        {
            if (!_isBound)
            {
                return;
            }

            Selection.SelectionChanged -= OnObjectSelectionChanged;
            _coreSelection.SelectionChanged -= OnCoreSelectionChanged;
            _isBound = false;
        }

        /// <summary>
        /// Unsubscribes from both selection services.
        /// </summary>
        public void Dispose()
        {
            Unbind();
        }

        private void OnObjectSelectionChanged(
            object sender,
            Deucarian.ObjectSelection.SelectionChangedEventArgs<TKey> args)
        {
            if (_isSyncing)
            {
                return;
            }

            RunGuarded(
                delegate
                {
                    if (args.HasSelection)
                    {
                        SelectCoreState(args.CurrentKey);
                    }
                    else
                    {
                        ClearCoreState();
                    }
                });
        }

        private void OnCoreSelectionChanged(
            object sender,
            Deucarian.CoreState.SelectionChangedEventArgs<TKey, T> args)
        {
            if (_isSyncing)
            {
                return;
            }

            RunGuarded(
                delegate
                {
                    if (args.HasSelection)
                    {
                        SelectObjectSelection(args.SelectedKey);
                    }
                    else
                    {
                        ClearObjectSelection();
                    }
                });
        }

        private void SelectCoreState(TKey key)
        {
            if (_coreSelection.HasSelection &&
                EqualityComparer<TKey>.Default.Equals(_coreSelection.SelectedKey, key))
            {
                return;
            }

            if (!_coreSelection.TrySelect(key, SelectionChangeMode.Programmatic))
            {
                ClearCoreState();
            }
        }

        private void SelectObjectSelection(TKey key)
        {
            if (Selection.HasSelection &&
                EqualityComparer<TKey>.Default.Equals(Selection.CurrentKey, key))
            {
                return;
            }

            if (!_commands.TrySelect(key, SelectionChangeReason.Programmatic))
            {
                ClearObjectSelection();
            }
        }

        private void ClearCoreState()
        {
            if (_coreSelection.HasSelection)
            {
                _coreSelection.Clear(SelectionChangeMode.Programmatic);
            }
        }

        private void ClearObjectSelection()
        {
            if (Selection.HasSelection)
            {
                _commands.ClearSelection(SelectionChangeReason.Cleared);
            }
        }

        private void RunGuarded(Action action)
        {
            _isSyncing = true;

            try
            {
                action();
            }
            finally
            {
                _isSyncing = false;
            }
        }
    }
}
