using System;

namespace Devin.UnityMcp
{
    // A handler result that completes later, possibly from a background thread.
    // The bridge watchdog fails it when the deadline passes.
    public sealed class Deferred
    {
        readonly DateTime _deadlineUtc;
        readonly object _gate = new object();
        Action<object, Exception> _cb;
        bool _done;
        object _result;
        Exception _error;

        public Deferred(int timeoutMs)
        {
            _deadlineUtc = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        }

        public void Complete(object result) => Finish(result, null);

        public void Fail(Exception e) => Finish(null, e ?? new Exception("unknown error"));

        void Finish(object r, Exception e)
        {
            Action<object, Exception> cb;
            lock (_gate)
            {
                if (_done) return; // first call wins
                _done = true;
                _result = r;
                _error = e;
                cb = _cb;
            }
            cb?.Invoke(_result, _error);
        }

        internal void OnDone(Action<object, Exception> cb)
        {
            bool callNow;
            object r;
            Exception e;
            lock (_gate)
            {
                callNow = _done;
                r = _result;
                e = _error;
                if (!_done) _cb += cb;
            }
            if (callNow) cb(r, e);
        }

        internal bool Expired(DateTime nowUtc)
        {
            lock (_gate) return !_done && nowUtc >= _deadlineUtc;
        }

        internal bool Done
        {
            get { lock (_gate) return _done; }
        }
    }
}
