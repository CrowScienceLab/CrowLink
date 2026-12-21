// Isolated CROW-TEST harness and a dedicated headless Chrome profile only.
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const root=path.resolve(__dirname,'..'),out=fs.mkdtempSync(path.join(root,'artifacts/mobile-review-')),smoke=path.join(root,'tmp/mobile-smoke');
const delay=ms=>new Promise(r=>setTimeout(r,ms));
(async()=>{
 let targets;
 for(let i=0;i<80&&!targets;i++){try{targets=await(await fetch('http://127.0.0.1:9231/json/list')).json()}catch{await delay(100)}}
 assert(targets,'Dedicated browser debug endpoint did not become ready');const target=targets.find(t=>t.type==='page');
 const ws=new WebSocket(target.webSocketDebuggerUrl);await new Promise((r,j)=>{ws.onopen=r;ws.onerror=j});let seq=0,chooser=null;const pending=new Map(),errors=[];
 ws.onmessage=e=>{const m=JSON.parse(e.data);if(m.id){const p=pending.get(m.id);if(p){pending.delete(m.id);m.error?p.reject(Error(m.error.message)):p.resolve(m.result)}}else if(m.method==='Runtime.exceptionThrown')errors.push(m.params.exceptionDetails.text);else if(m.method==='Page.fileChooserOpened')chooser=m.params};
 function call(method,params={}){return new Promise((resolve,reject)=>{const id=++seq;pending.set(id,{resolve,reject});ws.send(JSON.stringify({id,method,params}))})}
 async function evaluate(expression){const r=await call('Runtime.evaluate',{expression,userGesture:true,returnByValue:true,awaitPromise:true});if(r.exceptionDetails)throw Error(r.exceptionDetails.exception?.description||r.exceptionDetails.text);return r.result.value}
 async function until(expression){for(let n=0;n<100;n++){if(await evaluate(expression))return;await delay(100)}throw Error('Timed out: '+expression)}
 async function screenshot(name){const r=await call('Page.captureScreenshot',{format:'png'});fs.writeFileSync(path.join(out,name),Buffer.from(r.data,'base64'))}
 try{
  await call('Page.enable');await call('Runtime.enable');await call('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:true});
  await call('Browser.setDownloadBehavior',{behavior:'allow',downloadPath:out});
  await call('Page.navigate',{url:'http://127.0.0.1:45202/mobile'});await until("!!document.querySelector('#connect')");
  const code=fs.readFileSync(path.join(smoke,'mobile-harness-code.txt'),'utf8').trim();
  for(const size of [{width:320,height:480},{width:568,height:270},{width:390,height:844}]){
   await call('Emulation.setDeviceMetricsOverride',{...size,deviceScaleFactor:1,mobile:true});
   await delay(100);
   assert(await evaluate("(()=>{const p=document.querySelector('#pair');return p.scrollHeight<=p.clientHeight+1&&p.scrollWidth<=p.clientWidth+1&&document.querySelector('#connect').getBoundingClientRect().bottom<=innerHeight+1})()"),'Pairing overflow '+JSON.stringify(size));
  }
  await evaluate("window.__NativeWS=WebSocket;window.WebSocket=class extends window.__NativeWS{constructor(...args){super(...args);window.__lastSocket=this}}");
  await evaluate(`document.documentElement.requestFullscreen=()=>Promise.reject(new Error('test fullscreen unavailable'));document.querySelector('#code').value=${JSON.stringify(code)};document.querySelector('#connect').click()`);
  await until("document.body.classList.contains('connected')");
  assert(await evaluate("document.querySelector('header .pc').textContent==='Crow ScienceLab. Mobile Touchpad'"));
  assert(await evaluate("getComputedStyle(document.querySelector('#openExchange')).backgroundColor==='rgb(244, 205, 78)'"));
  await evaluate("document.querySelector('#openExchange').click()");
  assert.equal(await evaluate("!!document.querySelector('#downloadsHelp')"),false,'Unsupported mobile folder shortcut must be hidden');
  await evaluate("window.__realVV=window.visualViewport;window.__testVV=new EventTarget();Object.assign(window.__testVV,{height:330,offsetTop:0});Object.defineProperty(window,'visualViewport',{configurable:true,value:window.__testVV});document.querySelector('#phoneText').focus();window.dispatchEvent(new Event('resize'))");
  assert(await evaluate("document.querySelector('#phoneText').getBoundingClientRect().bottom<=330"),'First text input was hidden under visual keyboard viewport');
  await screenshot('mobile-chat-first-keyboard.png');
  await evaluate("document.querySelector('#phoneText').blur();Object.defineProperty(window,'visualViewport',{configurable:true,value:window.__realVV});window.dispatchEvent(new Event('resize'))");
  await evaluate("document.querySelector('#openExchange').click();document.querySelector('#chooseAttachment').click()");
  assert.deepEqual(await evaluate("[...document.querySelectorAll('#attachmentMenu button')].map(b=>b.textContent)"),['카메라','갤러리','파일']);
  assert.equal(await evaluate("document.querySelector('#cameraFile').getAttribute('capture')"),'environment');
  assert.equal(await evaluate("document.querySelector('#galleryFiles').accept"),'image/*');
  await call('Page.setInterceptFileChooserDialog',{enabled:true});
  const longName='첨부-긴파일이름-'.repeat(6)+'.pdf',longPath=path.join(smoke,longName);fs.writeFileSync(longPath,'test');
  await evaluate("document.querySelector('[data-picker=sharedFile]').click()");
  for(let i=0;i<50&&!chooser;i++)await delay(50);assert(chooser,'Native file chooser did not open');
  await evaluate("Object.defineProperty(document,'hidden',{configurable:true,get:()=>true});document.dispatchEvent(new Event('visibilitychange'));window.__lastSocket.close()");
  await delay(5600);
  await call('DOM.setFileInputFiles',{backendNodeId:chooser.backendNodeId,files:[path.join(root,'src/CrowLink.App/Assets/CrowLink.png'),longPath]});
  await evaluate("Object.defineProperty(document,'hidden',{configurable:true,get:()=>false});document.dispatchEvent(new Event('visibilitychange'))");
  await until("document.body.classList.contains('connected')&&document.querySelector('#chatStatus').textContent==='연결됨'");
  await until("document.querySelectorAll('.chat-draft-item').length===2");
  assert(await evaluate("document.body.classList.contains('connected')"),'File selection disconnected the phone');
  for(const size of [{width:320,height:640},{width:844,height:390}]){
   await call('Emulation.setDeviceMetricsOverride',{...size,deviceScaleFactor:1,mobile:true});
   await evaluate("new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(resolve)))");
   assert(await evaluate("(()=>{const c=document.querySelector('#chatComposer').getBoundingClientRect();return [...document.querySelectorAll('.chat-draft-item')].every(e=>{const r=e.getBoundingClientRect();return r.left>=c.left&&r.right<=c.right+1})})()"),'Selected attachments escaped composer');
   assert(await evaluate("document.querySelector('#chatComposer').getBoundingClientRect().bottom<=innerHeight+1"),'Composer controls escaped short-screen viewport');
   if(size.height===390)await screenshot('mobile-chat-landscape.png');
  }
  await call('Emulation.setDeviceMetricsOverride',{width:390,height:844,deviceScaleFactor:1,mobile:true});
  await screenshot('mobile-chat-selection.png');
  await evaluate("document.querySelector('.chat-draft-item button').click()");await until("document.querySelectorAll('.chat-draft-item').length===1");
  assert((await evaluate("document.querySelector('#chatDraftPreview').textContent")).includes(longName),'Delete removed wrong attachment');
  await evaluate("document.querySelector('#clearChatDraft').click()");assert.equal(await evaluate("document.querySelectorAll('.chat-draft-item').length"),0);
  await evaluate("document.querySelector('#openExchange').click();document.querySelector('#phoneText').value='모바일 한글 채팅 <script>실행되지 않는 글</script>';document.querySelector('#sendSharedText').click()");
  await until("document.querySelector('#chatHistory').textContent.includes('PC에서 받은 채팅 답장')");
  await until("[...document.querySelectorAll('.chat-message')].some(e=>e.textContent.includes('PC에서 받은 채팅 답장')&&e.querySelector('.chat-meta')?.textContent==='완료 - 복사')");
  assert(await evaluate("[...document.querySelectorAll('.chat-meta')].every(e=>Math.abs(e.getBoundingClientRect().right-e.lastElementChild.getBoundingClientRect().right)<2&&!e.querySelector('button'))"),'Chat actions must be right-aligned hyperlinks');
  await until("[...document.querySelectorAll('.chat-message')].some(e=>e.textContent.includes('CrowLink.png')&&e.textContent.includes('수락하면 다운로드 폴더에 저장됩니다'))");
  await evaluate("(()=>{const c=[...document.querySelectorAll('.chat-message')].find(e=>e.textContent.includes('CrowLink.png'));[...c.querySelectorAll('button')].find(b=>b.textContent==='수락').click()})()");
  await until("[...document.querySelectorAll('.chat-message')].some(e=>e.textContent.includes('CrowLink.png')&&e.textContent.includes('완료')&&e.querySelector('img')?.naturalWidth>0)");
  // A pasted image must stay local until Send, even when its preview cannot decode.
  await evaluate("(()=>{const d=new DataTransfer();d.items.add(new File([new Uint8Array([1,2,3])],'raw-image.png',{type:'image/png'}));document.querySelector('#phoneText').dispatchEvent(new ClipboardEvent('paste',{clipboardData:d,bubbles:true,cancelable:true}))})()");
  assert((await evaluate("document.querySelector('#chatDraftStatus').textContent")).includes('아직 보내지 않음'));
  let state=JSON.parse(fs.readFileSync(path.join(smoke,'chat-state.json'),'utf8'));assert(!state.some(m=>m.Name==='raw-image.png'),'Paste uploaded image before Send');
  await screenshot('mobile-chat-draft.png');
  await evaluate("document.querySelector('#sendSharedText').click()");
  await until("[...document.querySelectorAll('.chat-message')].some(e=>e.textContent.includes('raw-image.png')&&e.textContent.includes('완료'))");
  // General files remain sender-side until the harness explicitly accepts them.
  await evaluate("(()=>{const d=new DataTransfer();d.items.add(new File(['HWP raw upload payload'],'phone-test.hwp',{type:'application/octet-stream'}));const i=document.querySelector('#sharedFile');i.files=d.files;i.dispatchEvent(new Event('change',{bubbles:true}));document.querySelector('#sendSharedText').click()})()");
  await until("[...document.querySelectorAll('.chat-message')].some(e=>e.textContent.includes('phone-test.hwp')&&e.textContent.includes('수락 대기'))");
  await screenshot('mobile-chat-offer.png');
  await until("[...document.querySelectorAll('.chat-message')].some(e=>e.textContent.includes('phone-test.hwp')&&e.textContent.includes('완료'))");
  await evaluate("(()=>{const c=[...document.querySelectorAll('.chat-message')].find(e=>e.textContent.includes('PC-test.pdf'));[...c.querySelectorAll('button')].find(b=>b.textContent==='수락').click()})()");
  await until("[...document.querySelectorAll('.chat-message')].some(e=>e.textContent.includes('PC-test.pdf')&&e.textContent.includes('완료'))");
  assert(fs.readFileSync(path.join(out,'PC-test.pdf')).equals(fs.readFileSync(path.join(smoke,'PC-test.pdf'))),'Acceptance did not automatically download the PDF');
  const freshDownload='PC-test-'+Date.now()+'.pdf';
  await evaluate(`(()=>{const c=[...document.querySelectorAll('.chat-message')].find(e=>e.textContent.includes('PC-test.pdf'));const a=c.querySelector('a[download]');a.download=${JSON.stringify(freshDownload)};a.click()})()`);
  for(let i=0;i<50&&!fs.existsSync(path.join(out,freshDownload));i++)await delay(100);
  assert(fs.readFileSync(path.join(out,freshDownload)).equals(fs.readFileSync(path.join(smoke,'PC-test.pdf'))),'Downloaded PDF differs from source');
  state=JSON.parse(fs.readFileSync(path.join(smoke,'chat-state.json'),'utf8'));
  const hwp=state.find(m=>m.Name==='phone-test.hwp'),img=state.find(m=>m.Name==='raw-image.png');
  assert.equal(fs.readFileSync(hwp.LocalPath,'utf8'),'HWP raw upload payload');assert(fs.readFileSync(img.LocalPath).equals(Buffer.from([1,2,3])));
  await screenshot('mobile-chat-completed.png');assert.deepEqual(errors,[],'Browser JavaScript runtime errors');
  const cacheFile=hwp.LocalPath;
  await evaluate("document.querySelector('#stop').click()");
  assert(fs.existsSync(cacheFile),'Accepted completed file was deleted at conversation end');
  assert.equal(await evaluate("document.querySelector('#chatHistory').children.length"),0,'Ended browser chat retained temporary messages');
  console.log('PASS real browser: picker screen exit >5s + socket loss recovers, first keyboard viewport visible, shared live status/branding/yellow menus, hidden folder guide, drafts, transfer/download integrity, automatic saving, copy-only text, completed-file retention');
 }catch(e){await screenshot('mobile-chat-failure.png').catch(()=>{});throw e}
 finally{await call('Browser.close').catch(()=>{});ws.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
