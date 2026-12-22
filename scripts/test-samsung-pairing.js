// API-contract simulation, not a physical Samsung compatibility test.
const fs=require('fs'),vm=require('vm'),assert=require('assert'),crypto=require('crypto');
const transcript=[],memory=new Map(),url='http://192.168.1.10:8787';
const nonce='0123456789abcdef0123456789abcdef',token='f'.repeat(64);
let accepted=false,code='',device='';
const h=(key,n,d,p)=>crypto.createHmac('sha256',key).update(n+'|'+d+'|'+p).digest('hex');
function XMLHttpRequest(){
 this.open=(method,raw)=>{this.method=method;this.raw=raw;};
 this.send=()=>{
  const u=new URL(this.raw); transcript.push([this.method,this.raw]);
  let status=0,body='';
  if(u.origin===url){
    device=u.searchParams.get('device')||device;
    if(u.pathname==='/dex-tizen/challenge'&&!accepted){status=200;body=JSON.stringify({nonce});}
    if(u.pathname==='/dex-tizen/offer'&&!accepted&&this.method==='POST'){
      assert.equal(u.searchParams.get('nonce'),nonce);
      assert.equal(u.searchParams.get('proof'),h(code,nonce,device,'offer'));
      accepted=true;status=200;body=JSON.stringify({token,serverProof:h(code,nonce,device,'accept|'+token)});
    }
    if(u.pathname==='/dex-tizen/resume'&&accepted){
      let n=u.searchParams.get('nonce');
      if(u.searchParams.get('proof')===h(token,n,device,'resume')){
        status=200;body=JSON.stringify({serverProof:h(token,n,device,'resumed')});
      }
    }
  }
  setImmediate(()=>{this.status=status;this.responseText=body;this.onload();});
 };
}
const platform={localAddress(cb){cb('192.168.1.5');}};
const window={GAMETRANSLATOR_PLATFORM:platform,crypto:crypto.webcrypto,localStorage:{getItem:k=>memory.get(k)||'',setItem:(k,v)=>memory.set(k,v)}};
vm.runInNewContext(fs.readFileSync('tv/tizen/pairing.js','utf8'),{window,XMLHttpRequest,Uint8Array,setTimeout,clearTimeout,Date});
async function runPairing(){
 await new Promise((resolve,reject)=>platform.startTizenPairing(result=>{
   if(result.error)return reject(new Error('unexpected pairing error'));
   if(result.code){code=result.code;assert(/^[0-9]{6}$/.test(code));}
   if(result.address){assert.equal(result.address,url);resolve();}
 },false));
 assert.equal(platform.tizenEventUrl(url),url+'/dex-tizen/events?token='+token);
 assert.equal(platform.tizenEventUrl('http://192.168.1.99:8787'),null);
 assert(!transcript.some(([m,u])=>u.includes('token='+token)||u.includes('code='+code)));
 transcript.length=0;
 await new Promise((resolve,reject)=>platform.startTizenPairing(result=>{
   if(result.error)return reject(new Error('unexpected resume error'));
   assert(!result.code);
   if(result.address){assert.equal(result.address,url);resolve();}
 },false));
 assert(transcript.some(([m,u])=>u.includes('/dex-tizen/resume?')));
 assert(!transcript.some(([m,u])=>u.includes(token)));
 console.log('Samsung simulated PIN offer + verified token resume passed; no hardware claim.');
}
runPairing().then(()=>process.exit(0),e=>{console.error(e);process.exit(1);});
setTimeout(()=>{console.error('timed out');process.exit(1);},6000);
