using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Studio;

sealed partial class Viewer {
    CancellationTokenSource? run;
    internal volatile bool TestingFrames;
    internal volatile bool ReduceFrames;
    internal Action? EnableFrameSaving;
    volatile string frameSummary="";
    internal string FrameSummary=>frameSummary;
    string stage="";
    void CancelTest(){run?.Cancel();}
    void SetStage(string value){
        stage=value;
        if(value.Length>0)status.Text=value;
    }
    // Only use the extra minimise step after this connection passed the test.
    // Do not change the child display, graphics settings, registry or credentials.
    internal void StandardFrames(){
        ReduceFrames=false;
        CancelTest();
        if(Parked&&!ending&&!failed)ResumeOutput();
        Changed?.Invoke();
    }
    internal async void TestFrames(){
        if(TestingFrames||Verifying||!Online||ending||failed||childId<=0||IsDisposed)return;
        if(Parked)Reveal();
        if(!Visible||Parked)return;
        using var source=new CancellationTokenSource();
        run=source;
        TestingFrames=true;
        bool testPark=false;
        try{
            if(MessageBox.Show(this,
                "Keep a moving scene on Desktop 2. Pause any macro that needs to see the screen.\n\n"+
                "MultiSeat will measure the display stream, minimise the viewer for about four seconds, then reopen it. "+
                "Screen detection may pause. Show the viewer early to cancel.",
                "Test background graphics",MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK)return;
            var token=source.Token;
            void Verify(bool parked){
                token.ThrowIfCancellationRequested();
                if(ending||failed||Verifying||IsDisposed||!Online||Parked!=parked||Program.Child!=childId)
                    throw new OperationCanceledException();
            }
            Verify(false);
            ReduceFrames=false;
            frameSummary="";
            SetStage("1 of 3   ·   Measuring visible frames");
            using var counter=await Task.Run(()=>new FrameCounter(childId),token);
            Task<double> Sample()=>Task.Run(()=>counter.Read(token),token);
            Verify(false);
            double open=await Sample();
            Verify(false);
            if(open<8){
                frameSummary="Too little movement to test";
                MessageBox.Show(this,"Keep a moving scene visible and try again. Standard hiding stays on.","Background graphics");
                return;
            }
            SetStage("2 of 3   ·   Measuring hidden frames");
            testPark=true;
            ParkCore(true);
            Verify(true);
            if(!controlParked)throw new InvalidOperationException();
            double hidden=await Sample();
            Verify(true);
            testPark=false;
            SetStage("3 of 3   ·   Checking display recovery");
            RevealCore();
            double restored=await Sample();
            Verify(false);
            bool reduced=FrameCounter.Reduced(open,hidden,restored);
            frameSummary=$"Display FPS   {open:0.0} → {hidden:0.0} → {restored:0.0}";
            string report=$"Viewer output in frames per second\n\nOpen     {open:0.0}\nHidden     {hidden:0.0}\nReopened     {restored:0.0}\n\n"+
                "These numbers measure the display stream. They do not measure game FPS or verify macro detection.\n\n";
            SetStage("Test complete");
            if(reduced){
                var answer=MessageBox.Show(this,report+
                    "Enable frame saving on hide? MultiSeat keeps frames live when it detects Revolution. Other screen-reading apps may pause. You can turn this off in Settings.",
                    "Fewer display frames detected",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2);
                Verify(false);
                if(answer==DialogResult.Yes)EnableFrameSaving?.Invoke();
            }else MessageBox.Show(this,report+
                "The test needs a drop of at least 50% and a recovery to at least 70% of the starting rate. Standard hiding stays on.",
                "No reliable saving detected");
        }catch(OperationCanceledException){
            frameSummary="Test cancelled";
        }catch(Exception){
            ReduceFrames=false;
            frameSummary="Test unavailable";
            if(testPark&&!source.IsCancellationRequested&&!ending&&!failed&&!IsDisposed){
                testPark=false;
                RevealCore();
            }
            if(!source.IsCancellationRequested&&!ending&&!failed&&!IsDisposed&&!Parked)
                MessageBox.Show(this,"MultiSeat couldn't verify the Windows display counter or minimise state. Standard hiding stays on.","Test unavailable");
        }finally{
            run=null;
            TestingFrames=false;
            if(!ending&&!failed&&!IsDisposed){
                if(testPark&&Parked){
                    if(!source.IsCancellationRequested)RevealCore();
                    else if(!ReduceFrames)ResumeOutput();
                }
                SetStage("");
                Changed?.Invoke();
            }
        }
    }
}
