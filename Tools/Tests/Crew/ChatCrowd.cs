using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // Four people who write to each other over bad links: in two parties, two
    // on one ship, in flight, on foot far away, through a stall and after a
    // friend comes back late.
    public sealed partial class Crowd
    {
        CrewChat Chat => crew.Get<CrewChat>();
        int Me => Role[^1]-'0';
        double wideAt=double.NegativeInfinity;
        int Count(string text) => Chat.Lines.Count(l=>l.Text==text);
        ChatLine Line(string text) => Chat.Lines.LastOrDefault(l=>l.Text==text);

        // The longest line there is, in the letters of four languages.
        static readonly string[] Long=
        {
            string.Concat(Enumerable.Repeat("Hold the ramp, I bring <b>two</b> cells & 3 m² of sheet. ",5))[..240],
            string.Concat(Enumerable.Repeat("你们好，有人在水边吗？",30))[..240],
            string.Concat(Enumerable.Repeat("Привет, корабль! كيف الحال؟ ",12))[..240],
            string.Concat(Enumerable.Repeat("สวัสดีครับ น้ำใสไหม こんにちは。",12))[..240]
        };

        void Expect(bool ok,string what)
        {
            if(!ok) throw new InvalidOperationException("chat: "+what);
            Say("CHAT "+what);
        }

        IEnumerator All(string stage)
        {
            string At(int n) => System.IO.Path.Combine(Run,$"crowd{n}.chat-{stage}");
            System.IO.File.WriteAllText(At(Me),"");
            yield return Wait("all four at chat "+stage,()=>Enumerable.Range(0,Size).All(n=>System.IO.File.Exists(At(n))));
        }

        IEnumerator Wide(string text)
        {
            yield return new WaitForSeconds((float)Math.Max(0,wideAt+5.3-Time.unscaledTimeAsDouble));
            wideAt=Time.unscaledTimeAsDouble;
            Chat.Say(ChatText.Global,text);
        }

        void Ask(CrewAction action,int target)
        {
            if(!crew.Can(action,target)) throw new InvalidOperationException($"chat: {action} to {target} is not allowed");
            crew.Act(action,target);
        }

        IEnumerator Join(int captain,int friend)
        {
            // Whoever drops out for a moment keeps the place in its party.
            if(Named(captain)!=null && Named(friend)?.Leader==Named(captain).Peer) yield break;
            if(Me==captain) Ask(CrewAction.Invite,Named(friend).Peer);
            if(Me==friend)
            {
                yield return Wait("invited",()=>Named(friend).InvitedBy==Named(captain).Peer);
                Ask(CrewAction.Accept,Named(captain).Peer);
            }
            yield return Wait($"party of {captain} and {friend}",()=>Named(captain)!=null && Named(friend)?.Leader==Named(captain).Peer);
        }

        // On the ground. 0 with 2 aboard, 1 and 3 in another party.
        IEnumerator Talk()
        {
            yield return Wait("talk",()=>Told("talk"),60);
            yield return All("start");
            yield return Wide(ChatText.Fit(Long[Me]));
            yield return Wait("the longest lines of the three others",()=>Enumerable.Range(0,Size).All(n=>Count(ChatText.Fit(Long[n]))==1),20);
            yield return Join(0,2);
            yield return Join(1,3);
            if(Me==2) Ask(CrewAction.Board,Named(0).Peer);
            yield return Wait("2 aboard with 0",()=>Named(2).Aboard==Named(0).Peer);
            yield return All("aboard");
            string[] names={"party","ship","near"};
            int[] channels={ChatText.Party,ChatText.Ship,ChatText.Nearby};
            for(int i=0;i<3;i++) Chat.Say(channels[i],names[i]+" "+Me);
            // Everything that was sent before it has arrived when this one does.
            yield return Wide("end "+Me);
            yield return Wait("the last line of everybody",()=>Enumerable.Range(0,Size).All(n=>Count("end "+n)==1),20);
            yield return Wait("all receipts",()=>Chat.Lines.All(l=>!l.Waiting));
            int friend=(Me+2)%4;
            bool deck=Me is 0 or 2,near=false;
            for(int n=0;n<Size;n++)
            {
                if(n==Me) continue;
                double apart=Chat.Apart(crew.LocalPeer,Named(n).Peer);
                string got=string.Concat(names.Select(w=>Count(w+" "+n)));
                // The berths of the fixed seed lie within suit radio of each other.
                bool close=n==friend && deck || apart<=100;
                near|=close;
                string wanted=(n==friend?deck?"11":"10":"00")+(close?"1":"0");
                Expect(got==wanted,$"from {n}, {apart:F0} m away, party ship near arrived {got}, wanted {wanted}");
            }
            Expect(Line("party "+Me) is { Unheard:false } && Line("ship "+Me).Unheard==!deck && Line("near "+Me).Unheard==!near,"the writer is told where nobody heard it");
            Expect(Chat.Listeners(ChatText.Global)==3 && Chat.Listeners(ChatText.Party)==1 && Chat.Listeners(ChatText.Ship)==(deck?1:0),"the count above the text agrees");
            yield return All("rules");

            // 1 mutes 2. The last line of 0 proves that nothing else is on its way.
            if(Me==1) Chat.Mute(Named(2).Peer,Named(2).Name,false);
            yield return new WaitForSeconds(1.5f);
            yield return All("muted");
            if(Me==2)
            {
                yield return Wide("from a muted person");
                yield return Wait("their receipt",()=>Line("from a muted person") is { Waiting:false,Unheard:false });
            }
            yield return All("muted-said");
            if(Me==0) yield return Wide("after the muted one");
            yield return Wait("the line behind it",()=>Count("after the muted one")==1);
            Expect(Count("from a muted person")==(Me==1?0:1),"only the one who muted does not get it");
            if(Me==1) Chat.Allow(Named(2).Name);
            if(Me==2) Ask(CrewAction.Return,Named(2).Peer);
            yield return Wait("2 back on their own ship",()=>Named(2).Aboard==Named(2).Peer);
            yield return All("done");
        }

        // At the helm in a turn. The panel gets the events of a window, and the
        // keyboard still holds a flight key.
        IEnumerator TalkAloft()
        {
            Press(Key.Enter);
            yield return null;
            Press();
            yield return null;
            Expect(game.Chat.Open,"Enter opens it in flight");
            var pen=game.Chat.Composer;
            Press(Key.S,Key.A);
            // It has just left the ground and still climbs to its hover.
            yield return new WaitForSeconds(6);
            yield return Wait("the ship holds still by itself",()=>game.PilotSpeed<.3f);
            double height=game.Local.Position.y;
            void Hit(KeyCode key,char letter='\0',EventModifiers with=EventModifiers.None) => game.Chat.Keys(new Event { type=EventType.KeyDown,keyCode=key,character=letter,modifiers=with });
            pen.Typed("",0);
            string text=$"flying {Me}";
            pen.Typed(text,text.Length);
            for(int i=0;i<41;i++) { Hit(KeyCode.Tab,with:i%3==0?EventModifiers.Shift:EventModifiers.None); yield return null; }
            Expect(pen.Text==text,"forty-one quick tabs carry the text along");
            Hit(KeyCode.Alpha3,with:EventModifiers.Command);
            Expect(pen.Channel==ChatText.Party && pen.Text==text,"Command 3 ends in the party");
            yield return new WaitForSeconds(3);
            Expect(Math.Abs(game.Local.Position.y-height)<1.5 && game.PilotSpeed<1 && !game.Lost,$"the ship waits while its pilot writes, {game.PilotSpeed:F2} m/s, {game.Local.Position.y-height:F2} m");
            Press();
            yield return null;
            Hit(KeyCode.Return,'\n');
            Expect(!game.Chat.Open && pen.Text=="","Enter sends");
            yield return Wait("the friend on the ground heard it",()=>Line(text) is { Waiting:false,Unheard:false });
        }

        // 2 and 3 on foot, four metres apart and kilometres from every ship.
        IEnumerator TalkAfar(string friend)
        {
            Chat.Say(ChatText.Nearby,"out here "+Me);
            Chat.Say(ChatText.Party,"far from you "+Me);
            string theirs=$"out here {(Me==2?3:2)}";
            yield return Wait("a voice nearby from "+friend,()=>Line(theirs)?.Where.EndsWith(" m")==true && Count(theirs)==1);
            Say($"CHAT the line of {friend} says {Line(theirs).Where}");
            yield return Wait("the party back home heard it",()=>Line("far from you "+Me) is { Waiting:false,Unheard:false });
        }

        // The link of 1 hangs. Six lines of three people are written meanwhile.
        IEnumerator TalkStalled()
        {
            if(Me!=1) for(int i=0;i<2;i++) Chat.Say(ChatText.Global,$"stall {Me} {i}");
            yield return Wait("the six lines of the stall",()=>new[]{0,2,3}.All(n=>Count($"stall {n} 0")==1 && Count($"stall {n} 1")==1),30);
            Expect(!Chat.Lines.Any(l=>l.Channel<0 && l.Text.Contains("did not reach you")),"nothing was left out");
            // 0 and 1 never stood beside the walkers.
            if(Me<2) Expect(Chat.Lines.All(l=>!l.Text.StartsWith("out here")),"nobody back home reads what walkers say nearby");
            int far=Chat.Lines.FindIndex(l=>l.Text.StartsWith("far from you"));
            if(Me<2) Expect(far>=0 && Chat.Lines[far].Text=="far from you "+(Me+2) && Chat.Lines[far].Where.EndsWith(" km"),"the walker's party line says how far, "+Chat.Lines[far].Where);
        }

        // 2 comes back after a crash and joins a party that is talking.
        IEnumerator TalkLate()
        {
            yield return All("late");
            yield return Join(1,3);
            // The host restores 2 to 0's party after the crash.
            if(Me==2) Ask(CrewAction.Leave,crew.LocalPeer);
            yield return Wait("2 solo before the new invitation",()=>Named(2) is { } p && p.Leader==p.Peer);
            if(Me==1)
                for(int i=0;i<7;i++)
                {
                    Chat.Say(ChatText.Party,"earlier "+i);
                    if(i>2) yield return new WaitForSeconds(1.6f);
                }
            if(Me is 1 or 3) yield return Wait("the talk before",()=>Line("earlier 6") is { Waiting:false });
            yield return All("late-said");
            yield return Join(1,2);
            if(Me==2)
            {
                yield return Wait("the last lines of the party",()=>Count("earlier 6")==1);
                Expect(string.Join(",",Chat.Lines.Where(l=>l.Text.StartsWith("earlier")).Select(l=>l.Text[^1]+l.Where))==
                    string.Join(",",Enumerable.Range(2,5).Select(i=>i+"before you came")),"a late friend reads the last five lines once and in order");
                Chat.Say(ChatText.Party,"thanks for waiting");
            }
            yield return All("late-read");
            if(Me is 1 or 3) yield return Wait("the late friend",()=>Count("thanks for waiting")==1);
            Expect(Count("thanks for waiting")==(Me==0?0:1) && (Me!=0 || !Chat.Lines.Any(l=>l.Text.StartsWith("earlier"))),"whoever is not in the party read none of it");
            yield return All("late-done");
            Say("CHAT DONE");
        }
    }
}
