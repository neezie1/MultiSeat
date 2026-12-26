namespace Studio;

// The sign-in timeout and a brief loss of WTS information are different clocks.
// A session ID mismatch is never treated as a transient reading.
internal enum ConnectionResult { Waiting, Ready, Retry, Ended, Changed, TimedOut, Unverified }
internal sealed class ConnectionHealth {
    long? uncertainSince;
    internal ConnectionResult Observe(long nowMs,int clientState,int session,int established){
        if(established>0&&session>0&&session!=established)return ConnectionResult.Changed;
        if(clientState==1&&session>0){
            uncertainSince=null;
            return ConnectionResult.Ready;
        }
        if(clientState==0&&(established>0||nowMs>=4000))return ConnectionResult.Ended;
        if(established<=0)return nowMs>=90000?ConnectionResult.TimedOut:ConnectionResult.Waiting;
        uncertainSince??=nowMs;
        return nowMs-uncertainSince.Value>=5000?ConnectionResult.Unverified:ConnectionResult.Retry;
    }
}
