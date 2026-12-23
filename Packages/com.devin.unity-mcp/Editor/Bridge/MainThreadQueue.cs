using System;
using System.Collections.Concurrent;
using UnityEditor;

namespace Devin.UnityMcp
{
    public static class MainThreadQueue
    {
        static readonly ConcurrentQueue<Action> _queue = new ConcurrentQueue<Action>();

        static MainThreadQueue()
        {
            EditorApplication.update += Drain;
        }

        public static void Enqueue(Action action)
        {
            _queue.Enqueue(action);
        }

        static void Drain()
        {
            while (_queue.TryDequeue(out var action))
            {
                try { action(); }
                catch (Exception e) { UnityEngine.Debug.LogException(e); }
            }
        }
    }
}
