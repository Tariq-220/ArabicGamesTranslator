// API-contract simulation, not a physical Samsung compatibility test.
const fs = require('fs'), vm = require('vm'), assert = require('assert');
const code = fs.readFileSync('tv/tizen/platform.js', 'utf8');
function mock({ connected = [{type:'HDMI', number:2}], disconnected = [], current = {type:'HDMI',number:2}, activeIp, ethernet='192.168.1.5', wifi='192.168.1.6', activeError = false } = {}) {
  let selected = null, shown = 0, queried = [];
  const context = {
    window:{addEventListener(){}},
    webapis:{network:{getIp(){if(activeError)throw new Error('unavailable');return activeIp;}}},
    tizen:{
      systeminfo:{getPropertyValue(name,ok) {queried.push(name); ok(name==='VIDEOSOURCE'?{connected,disconnected}:{ipAddress:name==='ETHERNET_NETWORK'?ethernet:wifi});}},
      tvwindow:{
        setSource(source,ok){selected = source.number;ok();},
        show(ok,fail,rect,which,position){assert.equal(position,'BEHIND');assert.equal(which,'MAIN');shown++;ok();},
        getSource(which){assert.equal(which,'MAIN');return current;}
      },
      tvinputdevice:{registerKey(){}},
      application:{getCurrentApplication(){return{getRequestedAppControl(){return{}},exit(){}}}}
    }
  };
  vm.runInNewContext(code, context);
  return {platform:context.window.GAMETRANSLATOR_PLATFORM, inspect:()=>({selected,shown,queried})};
}
let a=mock(), state;
a.platform.showHdmi(2,{},s=>state=s);assert.equal(state,'playing');assert.equal(a.inspect().selected,2);assert.equal(a.inspect().shown,1);
a.platform.findConsolePort(port=>assert.equal(port,2));
a.platform.localAddress(ip=>assert.equal(ip,'192.168.1.5'));
a.platform.showHdmi(4,{},s=>state=s);assert.equal(state,'sourceError');
// Prefer the real connected adapter; invalid stale Ethernet must not override valid Wi-Fi.
a=mock({activeIp:'10.10.0.5',ethernet:'192.168.1.5'});a.platform.localAddress(ip=>assert.equal(ip,'10.10.0.5'));assert.equal(a.inspect().queried.length,0);
a=mock({activeIp:'0.0.0.0',ethernet:'0.0.0.0',wifi:'192.168.3.6'});a.platform.localAddress(ip=>assert.equal(ip,'192.168.3.6'));
a=mock({activeError:true,ethernet:'999.2.3.4',wifi:'8.8.8.8'});a.platform.localAddress(ip=>assert.equal(ip,null));
a=mock({activeError:true,ethernet:'172.25.2.3'});a.platform.localAddress(ip=>assert.equal(ip,'172.25.2.3'));
// Prefer current connected HDMI, else first connected HDMI; never choose an unconnected input by default.
const hdmi=n=>({type:'HDMI',number:n});
a=mock({connected:[hdmi(3),hdmi(1)],disconnected:[hdmi(2)],current:hdmi(3)});a.platform.findConsolePort(port=>assert.equal(port,3));
a=mock({connected:[hdmi(3),hdmi(1)],disconnected:[hdmi(2)],current:hdmi(2)});a.platform.findConsolePort(port=>assert.equal(port,1));
a=mock({connected:[],disconnected:[hdmi(2)]});a.platform.findConsolePort(port=>assert.equal(port,null));
console.log('Samsung TVWindow/network contracts passed (10 checks); no hardware claim.');
