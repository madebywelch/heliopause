using UnityEngine;

namespace Heliopause
{
    // A shuffled bag of recordings of the same action. No take repeats until
    // the others have played, and the bag never opens with the one just heard.
    internal sealed class Takes
    {
        readonly AudioClip[] clips;
        readonly System.Random random;
        int remaining;

        internal int Count => clips.Length;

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
            clips=found.ToArray();
            random=shuffle??new System.Random(path.Length*7919+count);
            remaining=clips.Length;
        }

        internal AudioClip Next()
        {
            if(clips.Length==0) return null;
            int start=remaining==0 && clips.Length>1 ? 1 : 0;
            if(remaining==0) remaining=clips.Length;
            int index=random.Next(start,remaining);
            var clip=clips[index];
            clips[index]=clips[--remaining];
            clips[remaining]=clip;
            return clip;
        }
    }
}
