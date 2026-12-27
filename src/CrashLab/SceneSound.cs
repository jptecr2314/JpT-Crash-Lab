using System;
using System.IO;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Audio;

namespace NuclearCrashLab {
 public sealed partial class NativeLab {
  // Capture only the two simulation FX buses. The master (including menu
  // audio), system audio and microphone are never written to a take.
  delegate bool AddBus(AudioMixerGroup bus,NativeArray<float> buffer,bool mute);
  AddBus addBus;
  BinaryWriter effectsWriter;
  AudioMixerGroup effectsBus,heavyBus;
  string effectsPath,fxIssue;
  int fxRate,fxChannels,fxFrames,fxSamples;
  float fxPeak;
  bool renderingFx;
  void StartEffects(string video){
   if(scenario.Scene?.EffectsAudio!=true)return;
   fxIssue="";fxPeak=0;fxFrames=fxSamples=0;effectsPath=video+".fx.wav";
   try{
    effectsBus=SoundManager.i.EffectsMixer;heavyBus=SoundManager.i.HeavyEffectsMixer;
    if(!effectsBus||effectsBus==SoundManager.i.MusicMixer||heavyBus==SoundManager.i.MusicMixer)
     throw new IOException("No isolated effects bus");
    addBus=(AddBus)Delegate.CreateDelegate(typeof(AddBus),typeof(AudioRenderer).GetMethod("AddMixerGroupSink",All));
    var config=AudioSettings.GetConfiguration();
    fxRate=config.sampleRate;
    switch(config.speakerMode){
     case AudioSpeakerMode.Mono:fxChannels=1;break;
     case AudioSpeakerMode.Quad:fxChannels=4;break;
     case AudioSpeakerMode.Surround:fxChannels=5;break;
     case AudioSpeakerMode.Mode5point1:fxChannels=6;break;
     case AudioSpeakerMode.Mode7point1:fxChannels=8;break;
     default:fxChannels=2;break;
    }
    renderingFx=AudioRenderer.Start();
    if(!renderingFx)throw new IOException("Unity audio capture unavailable");
    effectsWriter=new BinaryWriter(File.Create(effectsPath));effectsWriter.Write(new byte[44]);
   }catch(Exception ex){fxIssue=ex.Message;StopEffects();}
  }
  void WriteEffects(){
   if(!renderingFx)return;
   try{
    int n=AudioRenderer.GetSampleCountForCaptureFrame()*fxChannels;
    if(n<1)return;
    using(var discard=new NativeArray<float>(n,Allocator.Temp))
    using(var fx=new NativeArray<float>(n,Allocator.Temp))
    using(var heavy=new NativeArray<float>(n,Allocator.Temp)){
     bool first=addBus(effectsBus,fx,false);
     bool second=heavyBus&&heavyBus!=effectsBus&&addBus(heavyBus,heavy,false);
     if(!AudioRenderer.Render(discard)||(!first&&!second))throw new IOException("Unity failed to render effects");
     for(int i=0;i<n;i+=fxChannels){
      for(int ch=0;ch<2;ch++){
       int at=i+Math.Min(ch,fxChannels-1);
       float value=Mathf.Clamp(fx[at]+heavy[at],-1f,1f);
       fxPeak=Mathf.Max(fxPeak,Mathf.Abs(value));effectsWriter.Write((short)(value*32767));
      }
      fxSamples++;
     }
     fxFrames++;
    }
   }catch(Exception e){fxIssue=e.Message;StopEffects();}
  }
  void StopEffects(){
   if(effectsPath==null)return;
   var file=effectsPath;effectsPath=null;
   try{
    if(renderingFx)AudioRenderer.Stop();
    if(effectsWriter!=null){
     var w=effectsWriter;w.Seek(0,SeekOrigin.Begin);
     w.Write(0x46464952);w.Write(36+fxSamples*4);w.Write(0x45564157);w.Write(0x20746d66);
     w.Write(16);w.Write((short)1);w.Write((short)2);w.Write(fxRate);w.Write(fxRate*4);
     w.Write((short)4);w.Write((short)16);w.Write(0x61746164);w.Write(fxSamples*4);
    }
    if(fxPeak<=.00004f&&fxIssue=="")fxIssue="No audible effects on this take";
    Atomic(file+".json",new{fxFrames,fxRate,fxSamples,fxPeak,fxIssue,channels=2,bus=effectsBus?effectsBus.name:"",heavy=heavyBus?heavyBus.name:""});
   }catch(Exception e){fxIssue=e.Message;}
   finally{
    renderingFx=false;effectsWriter?.Dispose();effectsWriter=null;
    if(fxIssue!=""){Logger.LogWarning("Effects audio: "+fxIssue);uiMessage=fxIssue+" • silent export available";}
   }
  }
 }
}
