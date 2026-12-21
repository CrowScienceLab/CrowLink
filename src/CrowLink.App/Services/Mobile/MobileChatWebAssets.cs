namespace CrowLink.Services.Mobile;

internal static class MobileChatWebAssets
{
    public const string Html = """
<section id="exchange" class="is-hidden" aria-label="모바일 PC 채팅"><div class="exchange-card chat-layout">
 <div class="mobile-header"><div><div class="brand">CrowLink __CROWLINK_VERSION__</div><div class="pc">Crow ScienceLab. Mobile Touchpad</div></div><div class="header-actions"><button id="closeExchange" class="route-button"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M3 3h18v18H3ZM7 7h10M7 11h10M8 17h2m4 0h2"/></svg>터치패드</button><div id="chatStatus" class="connection-badge">연결 안 됨</div></div></div>
 <p>파일은 수락 후 전송됩니다. 이 대화는 현재 연결 동안만 표시됩니다. 파일당 64MB.</p>
 <div id="chatHistory" aria-live="polite"></div>
 <div id="chatComposer">
 <div id="chatDraftPreview"></div><textarea id="phoneText" maxlength="100000" placeholder="글을 쓰거나 텍스트·이미지를 붙여넣으세요"></textarea>
 <div class="exchange-actions"><button id="chooseAttachment" aria-expanded="false" aria-controls="attachmentMenu">파일 첨부</button><button id="sendSharedText">전송</button><button id="clearChatDraft">초안 비우기</button></div>
 <div id="attachmentMenu" hidden><button data-picker="cameraFile">카메라</button><button data-picker="galleryFiles">갤러리</button><button data-picker="sharedFile">파일</button></div>
 <input id="cameraFile" type="file" accept="image/*" capture="environment" hidden>
 <input id="galleryFiles" type="file" accept="image/*" multiple hidden>
 <input id="sharedFile" type="file" multiple hidden>
 <span id="chatDraftStatus" role="status"></span>
 </div>
 <p id="exchangeStatus" role="status"></p>
 <p>저장 완료는 브라우저의 다운로드 목록에서 확인하세요.</p>
 </div></section>
""";
    public const string Style = """
#exchange{background:#061017;overflow:hidden}.chat-layout{display:flex;flex-direction:column;height:100%;min-height:0;max-width:700px;width:100%;gap:5px}.chat-layout>p{margin:0;font-size:11px;flex:none}.exchange-head{flex:none}.exchange-head>strong{font-size:14px}.chat-top-actions{display:flex;justify-content:flex-end;flex:none}.chat-top-actions button{border:1px solid #ebca57;border-radius:12px;color:#f4d875;background:transparent;padding:2px 9px;font-size:10px;min-height:22px;line-height:16px}#chatHistory{flex:1 1 0;min-height:70px;overflow:auto;overscroll-behavior:contain;min-width:0}#chatComposer{flex:none;border:1px solid #31596a;border-radius:9px;padding:6px;min-width:0;width:100%;background:#0a1c26}.chat-layout #phoneText{display:block;width:100%;height:58px;min-height:45px;resize:none;box-sizing:border-box;font-size:12px;padding:5px}.chat-message{background:#112a36;border:1px solid #31596a;border-radius:10px;padding:8px;margin:7px 0 7px 16px;overflow-wrap:anywhere;min-width:0}.chat-message.mine{background:#123c40;margin:7px 16px 7px 0}.chat-message strong{display:block;font-size:12px}.chat-message pre{white-space:pre-wrap;font:inherit;font-size:13px;max-height:220px;overflow:auto;user-select:text;margin:7px 0}.chat-message img{display:block;max-width:100%;max-height:190px;object-fit:contain;margin:6px 0}.chat-progress{font-size:10px;color:#aad3dd;margin:4px 0}.chat-meta{display:flex;justify-content:flex-end;align-items:center;gap:4px;min-width:0;font-size:11px;line-height:18px;margin-top:5px;white-space:nowrap;color:#aad3dd}.chat-meta a{color:#77d9ff;text-decoration:underline;cursor:pointer;padding:0;margin:0;font-size:11px}.chat-actions{display:flex;gap:5px}.chat-layout button{cursor:pointer}.chat-layout .chat-actions button,.chat-layout .exchange-actions button,#attachmentMenu button{font-size:10px;line-height:16px;min-height:22px;padding:2px 7px;border-radius:5px}.chat-layout .exchange-actions{display:flex;flex-wrap:wrap;gap:5px;padding-top:5px}.chat-layout .exchange-head button{font-size:10px;padding:3px 8px}#attachmentMenu:not([hidden]){display:flex;gap:5px;margin-top:5px;padding:5px;border:1px solid #31596a;border-radius:6px}#chatDraftPreview{display:flex;flex-direction:column;gap:4px;max-height:112px;overflow:auto;min-width:0;width:100%;margin-bottom:4px}#chatDraftPreview:empty{display:none}.chat-draft-item{display:flex;align-items:center;gap:6px;min-width:0;width:100%;max-width:100%;padding:4px;border:1px solid #31596a;border-radius:6px;box-sizing:border-box}.chat-draft-item span{flex:1;min-width:0;overflow-wrap:anywhere;font-size:11px}.chat-draft-item img{flex:none;width:34px;height:34px;object-fit:cover}.chat-draft-item button{flex:none;font-size:10px;line-height:16px;padding:1px 5px;min-height:20px}#chatDraftStatus{display:block;font-size:10px;color:#aad3dd;margin-top:3px}#exchangeStatus{flex:none;max-height:34px;overflow:auto;font-size:10px}
@media(max-height:500px){#exchange{overflow-y:auto}.chat-layout>p:not(#exchangeStatus){display:none}#chatHistory{min-height:40px}#chatDraftPreview{max-height:60px}.chat-layout #phoneText{height:45px;min-height:40px}.chat-message img{max-height:100px}.chat-layout{gap:3px}}
.mobile-header{display:flex;align-items:center;justify-content:space-between;gap:8px;flex:none;flex-wrap:wrap}.mobile-header .brand{font-size:14px}.mobile-header .pc{font-size:10px;color:var(--muted)}.header-actions{display:flex;align-items:center;gap:7px;margin-left:auto}#openExchange,#closeExchange{display:inline-flex;align-items:center;gap:5px;font-size:12px;font-weight:700;padding:6px 9px;min-height:32px;border-radius:8px;background:#f4cd4e;color:#17212a;border:1px solid #ffe58a}.route-button svg{width:17px;height:17px;fill:none;stroke:currentColor;stroke-width:1.8}.connection-badge,#status{display:flex;align-items:center;gap:5px;font-size:10px;padding:5px 7px;min-height:25px;border:1px solid var(--line);border-radius:12px;white-space:nowrap}.connection-badge:before{content:'';width:6px;height:6px;background:#ffd57a;border-radius:50%}.connected .connection-badge{color:var(--green);border-color:#287456}.connected .connection-badge:before{background:var(--green)}.connecting .connection-badge{color:#ffd57a}.compact-chat .chat-layout>p:not(#exchangeStatus){display:none}.compact-chat #chatHistory{min-height:30px}.compact-chat #chatDraftPreview{max-height:44px}.compact-chat #phoneText{height:44px;min-height:38px}.compact-chat .chat-layout{gap:3px}.compact-chat #exchange{overflow-y:auto}
""";
    public const string Script = """
const exchange=document.querySelector('#exchange'),phoneText=document.querySelector('#phoneText');
const chatMessages=new Map(),chatFiles=new Map(),chatDownloads=new Map(),chatChunks=new Map(),chatUrls=new Set(),chatAccepted=new Set();
let chatDraft=[],chatGeneration=0,chatSending=false;
function exchangeMessage(message){document.querySelector('#exchangeStatus').textContent=message}
function chatId(){const b=new Uint8Array(16);crypto.getRandomValues(b);b[6]=(b[6]&15)|64;b[8]=(b[8]&63)|128;const h=[...b].map(v=>v.toString(16).padStart(2,'0')).join('');return `${h.slice(0,8)}-${h.slice(8,12)}-${h.slice(12,16)}-${h.slice(16,20)}-${h.slice(20)}`}
function chatUrl(blob){const url=URL.createObjectURL(blob);chatUrls.add(url);return url}
function chatAction(parent,label,action){const b=document.createElement('button');b.textContent=label;b.addEventListener('click',()=>Promise.resolve().then(action).catch(e=>exchangeMessage(e.message||'작업 실패')));parent.append(b);return b}
function chatSaveLink(parent,blob,name){const a=document.createElement('a');a.textContent='다운로드';a.download=name;a.href=chatUrl(blob);a.addEventListener('click',()=>exchangeMessage('저장을 요청했습니다. 브라우저 다운로드 목록에서 확인하세요.'));parent.append(a)}
function chatCopyLink(parent,action){const a=document.createElement('a');a.textContent='복사';a.href='#';a.addEventListener('click',e=>{e.preventDefault();Promise.resolve().then(action).catch(error=>exchangeMessage(error.message))});parent.append(a)}
function chatRender(m){
 let old=document.querySelector('[data-chat-id="'+m.id+'"]');const card=document.createElement('article');card.setAttribute('data-chat-id',m.id);card.className='chat-message'+(m.from==='phone'?' mine':'');
 const title=document.createElement('strong');title.textContent=(m.from==='phone'?'나 → PC':'PC → 나')+' · '+m.name;card.append(title);
 if(m.kind==='text'){const p=document.createElement('pre');p.textContent=m.text;card.append(p)}
 const blob=chatDownloads.get(m.id);
 const image=blob&&m.kind==='image'&&['image/png','image/jpeg','image/webp','image/gif'].includes(m.mime);
 if(image){const img=document.createElement('img');img.alt='전송한 이미지';img.src=chatUrl(blob);img.addEventListener('error',()=>{img.alt='미리보기 불가 · 원본을 저장하세요.'});card.append(img)}
 if(m.size&&m.state!=='완료'){const progress=document.createElement('div');progress.className='chat-progress';progress.textContent=(m.bytes||0).toLocaleString()+' / '+m.size.toLocaleString()+' bytes';card.append(progress)}
 const actions=document.createElement('div');actions.className='chat-actions';
 if(m.state==='수락 대기'&&m.from==='pc'){const notice=document.createElement('p');notice.textContent='수락하면 다운로드 폴더에 저장됩니다';card.append(notice);chatAction(actions,'수락',()=>{chatAccepted.add(m.id);send({type:'chatAccept',id:m.id})});chatAction(actions,'거절',()=>send({type:'chatReject',id:m.id}))}
 if(['수락 대기','전송 중','전달 중'].includes(m.state))chatAction(actions,'취소',()=>send({type:'chatCancel',id:m.id}));card.append(actions);
 const footer=document.createElement('div');footer.className='chat-meta';const status=document.createElement('span');status.textContent=m.state;footer.append(status);
 if(m.state==='완료'){
  if(m.kind==='text'||image){footer.append(document.createTextNode(' - '));chatCopyLink(footer,()=>m.kind==='text'?chatCopyText(m.text):chatCopyImage(blob))}
  if(m.kind!=='text'&&blob){footer.append(document.createTextNode(' - '));chatSaveLink(footer,blob,m.name)}
 }card.append(footer);
 if(old)old.replaceWith(card);else{document.querySelector('#chatHistory').append(card);card.scrollIntoView?.({block:'nearest'})}
}
async function chatCopyText(text){try{if(navigator.clipboard?.writeText){await navigator.clipboard.writeText(text);exchangeMessage('복사했습니다.');return}}catch{}const t=document.createElement('textarea');t.value=text;exchange.append(t);t.focus();t.select();const copied=document.execCommand('copy');t.remove();exchangeMessage(copied?'복사했습니다.':'말풍선의 글을 선택해 길게 누르거나 복사 메뉴를 사용하세요.')}
async function chatCopyImage(blob){try{if(!navigator.clipboard?.write||typeof ClipboardItem==='undefined')throw Error();let png=blob;if(blob.type!=='image/png'){const image=new Image();const url=chatUrl(blob);image.src=url;await image.decode();if(image.width*image.height>16000000)throw Error();const c=document.createElement('canvas');c.width=image.width;c.height=image.height;c.getContext('2d').drawImage(image,0,0);png=await new Promise(resolve=>c.toBlob(resolve,'image/png'));if(!png)throw Error()}await navigator.clipboard.write([new ClipboardItem({'image/png':png})]);exchangeMessage('이미지를 복사했습니다.')}catch{exchangeMessage('이 환경에서는 이미지 복사가 제한됩니다. 다운로드·저장 후 원하는 앱에 첨부하세요.')}}
function chatDiscard(d){if(d.preview){URL.revokeObjectURL(d.preview);chatUrls.delete(d.preview)}}
function chatClearDraft(){for(const d of chatDraft)chatDiscard(d);chatDraft=[];chatDraftRender()}
function chatDraftRender(){const p=document.querySelector('#chatDraftPreview');p.replaceChildren();for(const d of chatDraft){
 const row=document.createElement('div');row.className='chat-draft-item';
 if(d.file.type.startsWith('image/')){if(!d.preview)d.preview=chatUrl(d.file);const img=document.createElement('img');img.src=d.preview;img.alt='사진';img.addEventListener('error',()=>{img.style.display='none'});row.append(img)}
 const text=document.createElement('span');text.textContent=d.file.name||'붙여넣은 이미지';row.append(text);
 const remove=chatAction(row,'삭제',()=>{chatDiscard(d);chatDraft=chatDraft.filter(item=>item!==d);chatDraftRender()});remove.setAttribute('aria-label',(d.file.name||'이미지')+' 초안 삭제');p.append(row)
 }document.querySelector('#chatDraftStatus').textContent=chatDraft.length?chatDraft.length+'개 초안 · 아직 보내지 않음':''}
function chatStage(file,image){if(file.size>64*1024*1024)throw Error('파일은 64MB까지입니다.');if(image&&file.size>12*1024*1024)throw Error('채팅 이미지는 12MB까지입니다. 파일로 첨부하세요.');if(chatDraft.length>=8)throw Error('한 번에 8개까지 첨부하세요.');chatDraft.push({file,image});chatDraftRender()}
async function chatSendDraft(){
 if(!session){exchangeMessage('먼저 휴대폰을 연결하세요.');return}if(pickerActive||ws?.readyState!==1){exchangeMessage('첨부 선택에서 복귀해 연결 확인이 끝난 뒤 전송하세요.');return}if(chatSending)return;chatSending=true;
 try{const text=phoneText.value;if(text.trim()){const id=chatId();chatMessages.set(id,{id,kind:'text',name:'텍스트',text,from:'phone',state:'전달 중',size:0});chatRender(chatMessages.get(id));send({type:'chatText',id,text});phoneText.value=''}
  const drafts=chatDraft;chatClearDraft();for(const d of drafts){const id=chatId();chatFiles.set(id,d.file);send({type:'chatOffer',id,name:d.file.name||('붙여넣은이미지-'+id+'.png'),size:d.file.size,kind:d.image?'image':'file'})}exchangeMessage('전송 요청을 보냈습니다. 파일과 사진은 PC 수락을 기다립니다.');
 }catch(e){exchangeMessage(e.message)}finally{chatSending=false}
}
async function chatUpload(id,offset){const file=chatFiles.get(id),attempt=chatGeneration,owner=session;if(!file||offset<0||offset>=file.size){send({type:'chatCancel',id});return}const bytes=new Uint8Array(await file.slice(offset,offset+49152).arrayBuffer());if(attempt!==chatGeneration||owner!==session)return;let binary='';for(const b of bytes)binary+=String.fromCharCode(b);send({type:'chatChunk',id,offset,data:btoa(binary)})}
function chatReceive(m){
 try{
 if(m.type==='chatError'){exchangeMessage(m.message);chatFiles.delete(m.id);chatChunks.delete(m.id);chatAccepted.delete(m.id);return}
 if(m.type==='chatItem'){
  if(!/^[0-9a-f-]{36}$/i.test(m.id)||!['text','image','file'].includes(m.kind)||m.size>64*1024*1024||m.size<0)throw Error('잘못된 대화 데이터입니다.');
  chatMessages.set(m.id,m);if(m.from==='pc'&&m.kind!=='text'&&m.state==='전송 중'&&!chatChunks.has(m.id))chatChunks.set(m.id,{parts:[],offset:0});
  if(m.from==='phone'&&!['수락 대기','전송 중'].includes(m.state)){if(m.state==='완료'&&chatFiles.has(m.id))chatDownloads.set(m.id,chatFiles.get(m.id));chatFiles.delete(m.id)}
  if(['취소','거절','실패','시간 만료','중단 · 다시 전송','연결 종료 · 만료'].includes(m.state)){chatChunks.delete(m.id);chatAccepted.delete(m.id)}
  chatRender(m);exchange.classList.remove('is-hidden');
  if(m.from==='pc'&&m.kind==='text'&&m.state==='전달 중')send({type:'chatReceived',id:m.id});
  if(m.state==='완료')exchangeMessage(m.kind==='text'?'전송 완료 · 텍스트는 복사만 가능합니다.':'전송 완료 · 수락한 자료는 수신 기기에 저장됩니다. 휴대폰은 브라우저 다운로드 목록을 확인하세요.');
 }else if(m.type==='chatReady'){chatUpload(m.id,m.offset).catch(e=>{exchangeMessage(e.message);send({type:'chatCancel',id:m.id})})}
 else if(m.type==='chatChunk'){
  const entry=chatMessages.get(m.id),chunks=chatChunks.get(m.id);if(!entry||!chunks||m.offset!==chunks.offset||m.data.length>65540)throw Error('파일 수신 순서가 맞지 않습니다.');
  const bytes=Uint8Array.from(atob(m.data),c=>c.charCodeAt(0));if(!bytes.length||bytes.length>49152||chunks.offset+bytes.length>entry.size)throw Error('파일 크기가 맞지 않습니다.');
  chunks.parts.push(bytes);chunks.offset+=bytes.length;entry.bytes=chunks.offset;chatRender(entry);send({type:'chatPull',id:m.id,offset:chunks.offset});
 }else if(m.type==='chatEnd'){
  const entry=chatMessages.get(m.id),chunks=chatChunks.get(m.id);if(!entry||!chunks||chunks.offset!==entry.size)throw Error('불완전한 파일입니다.');
  const blob=new Blob(chunks.parts,{type:entry.mime||'application/octet-stream'});chatDownloads.set(m.id,blob);chatChunks.delete(m.id);
  if(chatAccepted.delete(m.id)){const link=document.createElement('a');link.href=chatUrl(blob);link.download=entry.name;link.hidden=true;document.body.append(link);link.click();link.remove();exchangeMessage('다운로드를 요청했습니다. 브라우저 다운로드 목록에서 저장 결과를 확인하세요.');}
  chatRender(entry);send({type:'chatReceived',id:m.id});
 }
 }catch(e){exchangeMessage(e.message);if(m.id){send({type:'chatCancel',id:m.id});chatChunks.delete(m.id)}}
}
function chatFinish(){chatGeneration++;chatAccepted.clear();chatFiles.clear();chatChunks.clear();chatDownloads.clear();chatMessages.clear();chatClearDraft();for(const url of chatUrls)URL.revokeObjectURL(url);chatUrls.clear();phoneText.value='';document.querySelector('#chatHistory').replaceChildren()}
function chatReset(){chatFinish()}
document.querySelector('#openExchange').addEventListener('click',()=>{release();exchange.classList.remove('is-hidden')});
document.querySelector('#closeExchange').addEventListener('click',()=>exchange.classList.add('is-hidden'));
document.querySelector('#sendSharedText').addEventListener('click',chatSendDraft);
document.querySelector('#clearChatDraft').addEventListener('click',()=>{chatClearDraft();phoneText.value=''});
document.querySelector('#chooseAttachment').addEventListener('click',()=>{const menu=document.querySelector('#attachmentMenu');menu.hidden=!menu.hidden;document.querySelector('#chooseAttachment').setAttribute('aria-expanded',String(!menu.hidden))});
for(const id of ['cameraFile','galleryFiles','sharedFile']){
 const button=document.querySelector('[data-picker="'+id+'"]');button.addEventListener('click',()=>{document.querySelector('#attachmentMenu').hidden=true;document.querySelector('#chooseAttachment').setAttribute('aria-expanded','false');openPicker(id)});
 document.querySelector('#'+id).addEventListener('change',e=>{try{for(const f of e.target.files)chatStage(f,false)}catch(error){exchangeMessage(error.message)}e.target.value='';pickerFinish();syncMobileViewport()});
 document.querySelector('#'+id).addEventListener('cancel',pickerFinish);
}
phoneText.addEventListener('paste',e=>{const images=[...(e.clipboardData?.files||[])].filter(f=>f.type.startsWith('image/'));if(!images.length)return;e.preventDefault();try{for(const file of images)chatStage(file,true);const text=e.clipboardData.getData?.('text/plain');if(text)phoneText.value+=text}catch(error){exchangeMessage(error.message)}});
""";
}
