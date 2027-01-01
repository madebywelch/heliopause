using UnityEngine;

namespace Heliopause
{
    // A shuffled bag of recordings of the same action. No take repeats until
    // the others have played, and the bag never opens with the one just heard.
    internal sealed class Takes
    {
        readonly ShuffleBag<AudioClip> clips;

        internal int Count => clips.Count;

        // The scene owns the first take of the original cues. Numbered
        // recordings in Resources extend it, or stand alone from 1.
        internal Takes(string path,int count,AudioClip first=null,System.Random shuffle=null)
        {
            var found=new System.Collections.Generic.List<AudioClip>(count);
            if(first) found.Add(first);
            for(int i=first?2:1;i<=count;i++)
            {
                var clip=Resources.Load<AudioClip>(path+i);
                if(clip) found.Add(clip);
            }
            clips=new(found.ToArray(),shuffle??new System.Random(path.Length*7919+count));
        }

        internal AudioClip Next() => clips.Next();
    }

    internal sealed class ShuffleBag<T>
    {
        readonly T[] items;
        readonly System.Random random;
        int remaining;

        internal int Count => items.Length;

        internal ShuffleBag(T[] items,System.Random random)
        {
            this.items=items;
            this.random=random;
            remaining=items.Length;
        }

        internal T Next()
        {
            if(items.Length==0) return default;
            // The last draw left its item at zero. Skip it on the first draw.
            int start=remaining==0 && items.Length>1 ? 1 : 0;
            if(remaining==0) remaining=items.Length;
            int index=random.Next(start,remaining);
            var item=items[index];
            items[index]=items[--remaining];
            items[remaining]=item;
            return item;
        }
    }
}
