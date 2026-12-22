// SPDX-License-Identifier: AGPL-3.0-only
'use strict';
var Service=require('webos-service'),dgram=require('dgram'),Session=require('./pairing').Session;
var service=new Service('com.gametranslator.tv.pairing'),current=null;
function stop(state){
  if(current!==state)return;
  current=null;clearTimeout(state.timer);
  try{state.socket.close();}catch(e){}
}
function respond(state,payload){
  if(current!==state)return;
  try{state.message.respond(payload);}catch(e){stop(state);}
}
service.register('pair',function(message){
  if(!message.isSubscription){message.respond({returnValue:false,errorText:'Subscription required'});return;}
  if(current)stop(current);
  var state={message:message,session:new Session(),socket:dgram.createSocket('udp4'),timer:null};
  current=state;
  state.socket.on('error',function(){respond(state,{returnValue:false,errorText:'Pairing listener unavailable'});stop(state);});
  state.socket.on('message',function(data,remote){
    if(current!==state)return;
    var answer=state.session.receive(data,remote);if(!answer)return;
    var packet=new Buffer(answer.reply,'ascii');
    state.socket.send(packet,0,packet.length,remote.port,remote.address,function(err){
      if(!answer.address||current!==state)return;
      if(err)respond(state,{returnValue:false,errorText:'Could not confirm pairing'});
      else respond(state,{returnValue:true,address:answer.address});
      stop(state);
    });
  });
  state.socket.bind(8789,'0.0.0.0',function(){
    if(current===state)respond(state,{returnValue:true,code:state.session.code});
  });
  state.timer=setTimeout(function(){respond(state,{returnValue:false,errorText:'Pairing expired'});stop(state);},300000);
},function(message){if(current&&current.message.uniqueToken===message.uniqueToken)stop(current);});
