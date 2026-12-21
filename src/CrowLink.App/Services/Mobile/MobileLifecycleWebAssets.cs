namespace CrowLink.Services.Mobile;

internal static class MobileLifecycleWebAssets
{
    public const string Script = """
let resumeToken='',pickerActive=false,pickerUntil=0,pickerReturned=false,pickerWait=null,pickerEndTimer=0,retryTimer=0;
function syncMobileViewport(){
 const panel=document.querySelector('#exchange'),v=window.visualViewport,h=v?.height||innerHeight,top=v?.offsetTop||0;
 panel.style.top=top+'px';panel.style.bottom='auto';panel.style.height=h+'px';body.classList.toggle('compact-chat',h<500);
 if(document.activeElement===document.querySelector('#phoneText')){
  const rect=document.querySelector('#phoneText').getBoundingClientRect();if(rect.bottom>top+h)document.querySelector('#phoneText').scrollIntoView?.({block:'nearest'});
 }
}
window.visualViewport?.addEventListener('resize',syncMobileViewport);window.visualViewport?.addEventListener('scroll',syncMobileViewport);
window.addEventListener('resize',syncMobileViewport);
document.querySelector('#phoneText').addEventListener('focus',()=>{syncMobileViewport();setTimeout(syncMobileViewport,100);setTimeout(syncMobileViewport,350)});
function pickerFinish(){
 if(!pickerActive)return;pickerReturned=true;
 if(ws?.readyState===1){send({type:'pickerEnd'});clearTimeout(pickerEndTimer);pickerEndTimer=setTimeout(()=>{if(pickerActive&&pickerReturned){ws?.close();resumePicker()}},2500)}
 else resumePicker();
}
async function openPicker(id){
 if(!session||ws?.readyState!==1){exchangeMessage('먼저 연결을 확인하세요.');return}
 if(pickerActive){exchangeMessage('이전 첨부 선택의 복귀 확인을 기다려 주세요.');return}
 pickerActive=true;pickerReturned=false;pickerUntil=Date.now()+300000;release();
 try{
  await new Promise((resolve,reject)=>{const timer=setTimeout(()=>{pickerWait=null;reject(Error('PC에 첨부 선택 대기를 등록하지 못했습니다.'))},3000);pickerWait=()=>{clearTimeout(timer);resolve()};send({type:'pickerBegin'})});
  document.querySelector('#'+id).click();
 }catch(e){exchangeMessage(e.message);pickerFinish()}
}
function lifecycleMessage(m){
 if(m.type==='pickerReady'){pickerUntil=Date.now()+Math.min(m.expiresMs||300000,300000);pickerWait?.();pickerWait=null;state('connected','첨부 선택 중');return true}
 if(m.type==='pickerEnded'){clearTimeout(pickerEndTimer);pickerActive=false;pickerReturned=false;pickerUntil=0;state('connected','연결됨');syncMobileViewport();return true}
 if(m.type==='resumed'){session=m.session;resumeToken=m.resumeToken;state('connected','연결 복구됨');if(pickerReturned)pickerFinish();return true}
 if(m.type==='resumeDenied'){pickerActive=false;resumeToken='';ws?.close();finish(m.message||'복귀 시간 만료');return true}
 return false;
}
function socketClosed(socket){
 if(ws!==socket)return;
 if(pickerActive&&resumeToken&&Date.now()<pickerUntil){state('connecting','첨부 복귀 대기');if(!document.hidden)resumePicker();return}
 finish(wasPaired?'연결 종료':'연결 끊김');
}
function resumePicker(){
 if(!pickerActive||!resumeToken||document.hidden)return;
 if(Date.now()>=pickerUntil){finish('첨부 복귀 시간 만료');return}
 if(ws&&ws.readyState<=1)return;
 clearTimeout(retryTimer);retryTimer=setTimeout(()=>{
  if(!pickerActive||document.hidden)return;
  const scheme=location.protocol==='https:'?'wss':'ws',socket=new WebSocket(`${scheme}://${location.host}/ws`);ws=socket;
  socket.onopen=()=>socket.send(JSON.stringify({type:'resume',session,token:resumeToken}));
  socket.onmessage=mobileMessage;socket.onclose=()=>socketClosed(socket);
 },250);
}
window.addEventListener('pagehide',()=>{if(!pickerActive&&session&&ws?.readyState===1)send({type:'disconnect'})});
document.addEventListener('visibilitychange',()=>{
 if(document.hidden){release();if(!pickerActive)send({type:'visibility',active:false})}
 else{syncMobileViewport();if(pickerActive){if(ws?.readyState!==1)resumePicker()}else send({type:'visibility',active:true})}
});
function endMobileLifecycle(){pickerActive=false;pickerReturned=false;pickerUntil=0;resumeToken='';clearTimeout(pickerEndTimer);clearTimeout(retryTimer);pickerWait=null}
syncMobileViewport();
""";
}
