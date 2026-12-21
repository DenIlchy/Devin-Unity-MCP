using System;
using System.Collections.Concurrent;
using UnityEditor;

namespace Devin.UnityMcp
{
    public static class MainThreadQueue
    {
        static readonly ConcurrentQueue<Action> _queue = new ConcurrentQueue<Action>();
        static volatile bool _wakeRequested;

        static MainThreadQueue()
        {
            EditorApplication.update += Drain;
        }

        public static void Enqueue(Action action)
        {
            _queue.Enqueue(action);
            _wakeRequested = true;
            // QueuePlayerLoopUpdate is main-thread only; requests arrive on the
            // HttpListener thread, so defer the wake call to the next update tick.
            try { EditorApplication.QueuePlayerLoopUpdate(); }
            catch (UnityEngine.UnityException) { }
        }

        static void Drain()
        {
            if (_wakeRequested)
            {
                _wakeRequested = false;
                EditorApplication.QueuePlayerLoopUpdate();
            }
            while (_queue.TryDequeue(out var action))
            {
                try { action(); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
            }
        }
    }
}
