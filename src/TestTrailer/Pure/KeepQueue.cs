namespace TestTrailer
{
    // A keep waiting for the area's name (spec 22), Unity-free so the tests cover it (tests/TestTrailer.Tests): while the
    // area is not known the latest keep waits and is written once it is; a new world drops it – a keep never crosses
    // worlds (written in the next one under that world's area with the old pose). Keeper holds one per player.
    internal sealed class KeepQueue<T>
    {
        private T _item;
        private bool _has, _told;

        public bool Has => _has;

        // A keep asked for: true – write it now (the area is known; anything queued is superseded); false – queued, the
        // latest replacing any before it (tell: the first time, to say it waits)
        public bool Ask(T item, bool areaKnown, out bool tell)
        {
            tell = false;
            if (!areaKnown)
            {
                _item = item;
                _has = true;
                if (!_told)
                {
                    _told = true;
                    tell = true;
                }
                return false;
            }
            Clear();
            return true;
        }

        // The queued keep, once the area is known (taken out of the queue)
        public bool Due(bool areaKnown, out T item)
        {
            item = default;
            if (!_has || !areaKnown)
                return false;
            item = _item;
            Clear();
            return true;
        }

        // A new world: the queued keep dropped (true when there was one) – the file keeps its previous line
        public bool Drop(out T item)
        {
            item = _item;
            bool had = _has;
            Clear();
            return had;
        }

        private void Clear()
        {
            _item = default;
            _has = false;
            _told = false;
        }
    }
}
