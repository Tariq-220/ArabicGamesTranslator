// SPDX-License-Identifier: AGPL-3.0-only
// Samsung apps initiate LAN connections; the PC never needs to listen on the TV.
(function () {
  'use strict';
  var platform = window.GAMETRANSLATOR_PLATFORM;
  if (!platform) return;
  var generation = 0, timer = null, running = false;
  var prefix = 'gametranslator.tizen.';
  function get(key) { try { return window.localStorage.getItem(prefix+key) || ''; } catch(e){return '';} }
  function set(key,value) { try { window.localStorage.setItem(prefix+key,value); } catch(e){} }
  function cryptoObject(){return window.crypto || window.msCrypto;}
  function bytes(n){
    var c=cryptoObject(); if(!c||!c.getRandomValues)throw new Error('secure random unavailable');
    var a=new Uint8Array(n); c.getRandomValues(a);return a;
  }
  function hex(a){var s='';for(var i=0;i<a.length;i++)s+=('0'+a[i].toString(16)).slice(-2);return s;}
  function pin(){
    var a; do{a=bytes(3);a=a[0]*65536+a[1]*256+a[2];}while(a>=16000000);
    return ('000000'+(a%1000000)).slice(-6);
  }
  function ascii(s){var a=new Uint8Array(s.length);for(var i=0;i<s.length;i++)a[i]=s.charCodeAt(i);return a;}
  function proof(code,nonce,device,purpose,done){
    var c=cryptoObject(),subtle=c&&c.subtle;
    if(!subtle){done(null);return;}
    try{
      subtle.importKey('raw',ascii(code),{name:'HMAC',hash:{name:'SHA-256'}},false,['sign']).then(function(key){
        return subtle.sign({name:'HMAC'},key,ascii(nonce+'|'+device+'|'+purpose));
      }).then(function(raw){done(hex(new Uint8Array(raw)));},function(){done(null);});
    }catch(e){done(null);}
  }
  function local(ip){
    var m=/^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})$/.exec(ip||'');
    if(!m||+m[2]>255||+m[3]>255||+m[4]>255)return false;
    return +m[1]===10||(+m[1]===172&&+m[2]>=16&&+m[2]<=31)||(+m[1]===192&&+m[2]===168)||(+m[1]===169&&+m[2]===254);
  }
  function validAddress(address) {
    var m=/^http:\/\/([0-9.]+):8787$/.exec(address||'');return m&&local(m[1]);
  }
  function tokenOk(token){return /^[0-9a-f]{64}$/.test(token);}
  function request(method,url,cb){
    var xhr=new XMLHttpRequest(), finished=false;
    function end(status,body){if(finished)return;finished=true;cb(status,body||'');}
    xhr.onload=function(){end(xhr.status,xhr.responseText);};
    xhr.onerror=xhr.ontimeout=function(){end(0,'');};
    try{xhr.open(method,url);xhr.timeout=1200;xhr.send();}catch(e){end(0,'');}
  }
  function stop(){generation++;running=false;clearTimeout(timer);}
  platform.stopTizenPairing=stop;
  platform.tizenEventUrl=function(address){
    var token=get('token');return validAddress(address)&&address===get('address')&&tokenOk(token)?
      address+'/dex-tizen/events?token='+token:null;
  };
  platform.startTizenPairing=function(report,force){
    stop();var epoch=generation;running=true;
    var token=get('token'), previous=get('address'), device=get('device');
    function alive(){return running&&epoch===generation;}
    function retry(fn,ms){if(alive())timer=setTimeout(fn,ms);}
    function fail(){if(alive()){stop();report({error:true});}}
    try {
      if(!/^[0-9a-f]{32}$/.test(device)){device=hex(bytes(16));set('device',device);}
      if(force){
        if(validAddress(previous)&&tokenOk(token))request('POST',previous+'/dex-tizen/forget?token='+token,function(){});
        token='';set('token','');set('address','');
      }
    }catch(e){fail();return;}
    var code='', codeAt=0;
    function announce(){
      try {code=pin();codeAt=Date.now();report({code:code});} catch(e){fail();}
    }
    function connect(address,newToken){
      if(!alive())return;set('token',newToken);set('address',address);stop();report({address:address});
    }
    function addresses(done){
      var ended=false;
      function finish(ip){
        if(ended)return;ended=true;
        var list=[],base;
        if(validAddress(previous))list.push(previous);
        if(local(ip)){base=ip.slice(0,ip.lastIndexOf('.'));for(var n=1;n<=254;n++){
          var address='http://'+base+'.'+n+':8787';
          if(address!==previous&&base+'.'+n!==ip)list.push(address);
        }}
        done(list);
      }
      setTimeout(function(){finish('');},3000);
      platform.localAddress(finish);
    }
    function probe(address,done){
      if(!alive())return;
      var path=address+'/dex-tizen/';
      if(tokenOk(token)){
        // Never advertise the bearer token across the subnet. Resume using
        // a random nonce and mutual HMAC proof; send the token to the
        // verified receiver only when constructing its EventSource URL.
        var resumeNonce=hex(bytes(16)),session=token;
        proof(session,resumeNonce,device,'resume',function(h){
          if(!alive())return;
          if(!h)return fail();
          request('GET',path+'resume?device='+device+'&nonce='+resumeNonce+'&proof='+h,function(status,body){
            if(!alive())return;
            if(status!==200)return done(false);
            var data;try{data=JSON.parse(body);}catch(e){return done(false);}
            if(!data||!tokenOk(data.serverProof))return done(false);
            proof(session,resumeNonce,device,'resumed',function(expected){
              if(!alive())return;
              if(expected&&expected===data.serverProof)connect(address,session);else done(false);
            });
          });
        });return;
      }
      request('GET',path+'challenge?device='+device,function(status,body){
        if(!alive())return;
        if(status!==200)return done(false);
        var nonce;try{nonce=JSON.parse(body).nonce;}catch(e){}
        if(!/^[0-9a-f]{32}$/.test(nonce||''))return done(false);
        var attempt=code;
        proof(attempt,nonce,device,'offer',function(h){
          if(!alive())return;
          if(!h)return fail();
          request('POST',path+'offer?device='+device+'&nonce='+nonce+'&proof='+h,function(status,body){
            if(!alive())return;
            if(status!==200)return done(false);
            var data;try{data=JSON.parse(body);}catch(e){return done(false);}
            if(!data||!tokenOk(data.token)||!tokenOk(data.serverProof))return done(false);
            proof(attempt,nonce,device,'accept|'+data.token,function(verify){
              if(!alive())return;
              if(verify&&verify===data.serverProof)connect(address,data.token);else done(false);
            });
          });
        });
      });
    }
    function cycle(){
      if(!alive())return;
      if(!tokenOk(token)&&(!code||Date.now()-codeAt>300000))announce();
      if(!alive())return;
      addresses(function(list){
        if(!alive())return;
        var i=0,active=0;
        function pump(){
          if(!alive())return;
          while(i<list.length&&active<16){active++;probe(list[i++],function(){active--;pump();});}
          if(!active&&i>=list.length)retry(cycle,2000);
        }
        pump();
      });
    }
    if(!tokenOk(token)){
      var c=cryptoObject();if(!c||!c.subtle){fail();return;}
      announce();
    }else report({reconnecting:true});
    cycle();
  };
})();
