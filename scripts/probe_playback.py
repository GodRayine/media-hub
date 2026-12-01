"""Optional Windows codec/load probe of the packaged libVLC. No GUI or system VLC.

Dummy outputs verify decoding/timing only; visible Direct3D and interaction QA is separate.
ABI: videolan/vlc tag 3.0.24 include/vlc/libvlc_media.h, libvlc_media_stats_t.
"""
from pathlib import Path
import argparse,ctypes as C,hashlib,json,os,time
class Stats(C.Structure):
    _fields_=[(n,C.c_float if n.startswith('f_') else C.c_int) for n in ['i_read_bytes','f_input_bitrate','i_demux_read_bytes','f_demux_bitrate','i_demux_corrupted','i_demux_discontinuity','i_decoded_video','i_decoded_audio','i_displayed_pictures','i_lost_pictures','i_played_abuffers','i_lost_abuffers','i_sent_packets','i_sent_bytes','f_send_bitrate']]
class Memory(C.Structure):
    _fields_=[('cb',C.c_uint32),('PageFaultCount',C.c_uint32)]+[(n,C.c_size_t) for n in ['PeakWorkingSetSize','WorkingSetSize','QuotaPeakPagedPoolUsage','QuotaPagedPoolUsage','QuotaPeakNonPagedPoolUsage','QuotaNonPagedPoolUsage','PagefileUsage','PeakPagefileUsage','PrivateUsage']]
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def probe(payload,files,seconds):
    native=payload/'libvlc/win-x64';dll_dir=os.add_dll_directory(str(native));os.environ['VLC_PLUGIN_PATH']=str(native/'plugins');vlc=C.CDLL(str(native/'libvlc.dll'))
    def api(name,ret,*args):
        fn=getattr(vlc,'libvlc_'+name);fn.restype=ret;fn.argtypes=list(args);return fn
    ptr=C.c_void_p;new=api('new',ptr,C.c_int,C.POINTER(C.c_char_p));release=api('release',None,ptr)
    media_new=api('media_new_path',ptr,ptr,C.c_char_p);media_release=api('media_release',None,ptr)
    create=api('media_player_new_from_media',ptr,ptr);destroy=api('media_player_release',None,ptr)
    play=api('media_player_play',C.c_int,ptr);stop=api('media_player_stop',None,ptr);state=api('media_player_get_state',C.c_int,ptr);clock=api('media_player_get_time',C.c_int64,ptr)
    stats=api('media_get_stats',C.c_int,ptr,C.POINTER(Stats))
    audio_track=api('audio_get_track',C.c_int,ptr);set_audio=api('audio_set_track',C.c_int,ptr,C.c_int)
    audio_delay=api('audio_get_delay',C.c_int64,ptr);set_audio_delay=api('audio_set_delay',C.c_int,ptr,C.c_int64)
    spu_delay=api('video_get_spu_delay',C.c_int64,ptr);set_spu_delay=api('video_set_spu_delay',C.c_int,ptr,C.c_int64)
    rate=api('media_player_get_rate',C.c_float,ptr);set_rate=api('media_player_set_rate',C.c_int,ptr,C.c_float)
    options=[b'--ignore-config',b'--no-video-title-show',b'--vout=dummy',b'--aout=dummy',b'--quiet'];instance=new(len(options),(C.c_char_p*len(options))(*options));assert instance
    rows=[]
    try:
        for path in files:
            path=path.resolve();media=media_new(instance,str(path).encode('utf-8'));assert media;player=create(media);assert player
            try:
                started=time.monotonic();cpu=time.process_time();assert play(player)==0
                deadline=started+45
                while clock(player)<1000 and time.monotonic()<deadline and state(player) not in [6,7]:time.sleep(.1)
                startup=time.monotonic()-started;assert clock(player)>=1000,f'No decoded playback: {path}'
                original_audio=audio_track(player);assert original_audio>=0
                assert set_audio(player,-1)==0 and audio_track(player)==-1
                assert set_audio(player,original_audio)==0 and audio_track(player)==original_audio
                assert set_audio_delay(player,50000)==0 and audio_delay(player)==50000
                assert set_spu_delay(player,-50000)==0 and spu_delay(player)==-50000
                assert set_rate(player,2)==0 and abs(rate(player)-2)<.01
                assert set_audio_delay(player,0)==0 and set_spu_delay(player,0)==0 and set_rate(player,1)==0
                playback_start=time.monotonic();cpu=time.process_time()
                while time.monotonic()-playback_start<seconds and state(player) not in [6,7]:time.sleep(.25)
                elapsed=time.monotonic()-playback_start;s=Stats();assert stats(media,C.byref(s))
                memory=Memory();memory.cb=C.sizeof(memory);kernel=C.WinDLL('kernel32');kernel.GetCurrentProcess.restype=ptr
                get_memory=C.WinDLL('psapi').GetProcessMemoryInfo;get_memory.argtypes=[ptr,C.POINTER(Memory),C.c_uint32];assert get_memory(kernel.GetCurrentProcess(),C.byref(memory),C.sizeof(memory))
                row={'file':str(path),'sha256':sha(path),'durationSeconds':elapsed,'startupTo1Second':startup,'positionMs':clock(player),'cpuSeconds':time.process_time()-cpu,'privateMB':memory.PrivateUsage/1048576,'workingSetMB':memory.WorkingSetSize/1048576,'nativeControlReadback':{'audioDisableRestore':True,'audioDelay50ms':True,'subtitleDelayMinus50ms':True,'rate2xThen1x':True},'stats':{n:getattr(s,n) for n,_ in s._fields_}}
                row['passed']=s.i_decoded_video>0 and s.i_decoded_audio>0 and s.i_demux_corrupted==0 and state(player)!=7 and row['positionMs']>=seconds*800 and row['privateMB']<1024
                rows.append(row)
            finally:stop(player);destroy(player);media_release(media)
    finally:release(instance);dll_dir.close()
    return {'passed':all(r['passed'] for r in rows),'payloadHostSha256':sha(payload/'MediaHub.Desktop.dll'),'secondsPerFile':seconds,'scope':'Packaged decoder with dummy audio/video outputs on this host. Not audible-quality, native rendering or minimum-spec certification. Native UI QA is separate.','files':rows}
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--payload',type=Path,required=True);p.add_argument('--out',type=Path,required=True);p.add_argument('--seconds',type=int,default=15);p.add_argument('files',type=Path,nargs='+');a=p.parse_args();result=probe(a.payload.resolve(),a.files,a.seconds);a.out.write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8');print(json.dumps({'passed':result['passed'],'cases':len(result['files'])}));raise SystemExit(0 if result['passed'] else 1)
