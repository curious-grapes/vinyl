"""Writes a 6 second sample of every file type Vinyl plays into testdata/Formats, for FormatTests.
Uses the full LibVLC of the NuGet package (Vinyl itself ships only the plugins in src/Vinyl/LibVlc.props).
Usage: python -I tools/make_formats.py      (after make_testlib.py: it takes a cover from there)"""
import concurrent.futures, ctypes as C, glob, os, sys, sysconfig, struct, time, math, zlib
R0=os.path.dirname(os.path.dirname(os.path.abspath(__file__))); O=os.path.join(R0,'testdata','Formats'); os.makedirs(O,exist_ok=True)
NG=os.environ.get('NUGET_PACKAGES') or os.path.expanduser('~/.nuget/packages')
CPU='arm64' if sysconfig.get_platform()=='win-arm64' else 'x64' # of this Python
V=os.path.normpath(sorted(glob.glob(NG+'/videolan.libvlc.windows/*/build/'+CPU))[-1]) # there after the first build
os.add_dll_directory(V); os.environ['VLC_PLUGIN_PATH']=V+'\\plugins'
L=C.CDLL(V+'\\libvlc.dll')
for n in 'libvlc_new libvlc_media_new_path libvlc_media_player_new_from_media'.split(): getattr(L,n).restype=C.c_void_p
def pcm(sec=6,rate=44100):
    b=bytearray()
    for i in range(sec*rate):
        v=int(6000*math.sin(i*2*math.pi*440/rate)*(0.6+0.4*math.sin(i/9000)))
        b+=struct.pack('<hh',v,int(v*.7))
    return bytes(b)
p=pcm(); R=44100
open(O+'\\sample.wav','wb').write(b'RIFF'+struct.pack('<I',36+len(p))+b'WAVEfmt '+struct.pack('<IHHIIHH',16,1,2,R,R*4,4,16)+b'data'+struct.pack('<I',len(p))+p)
be=bytearray(p); be[0::2],be[1::2]=p[1::2],p[0::2]
comm=struct.pack('>hIh',2,len(p)//4,16)+bytes.fromhex('400eac44000000000000')
body=b'AIFF'+b'COMM'+struct.pack('>I',18)+comm+b'SSND'+struct.pack('>III',len(p)+8,0,0)+bytes(be)
for e in 'aiff','aif': open(O+'\\sample.'+e,'wb').write(b'FORM'+struct.pack('>I',len(body))+body)
# Monkey's Audio 3.99, silent frames (the flag "silence" needs no coded data)
bpf=4608; tot=R*6; nf=(tot+bpf-1)//bpf
fr=b''.join(struct.pack('<III',0x80000000,3,0)+b'\0'*20 for _ in range(nf))
desc=52;hdr=24;seek=4*nf
st=[desc+hdr+seek+44+32*i for i in range(nf)]
ape=b'MAC '+struct.pack('<HHIIIIIII',3990,0,desc,hdr,seek,44,len(fr),0,0)+b'\0'*16+struct.pack('<HHIIIHHI',1000,0,bpf,tot-bpf*(nf-1),nf,16,2,R)+struct.pack('<%dI'%nf,*st)+open(O+'\\sample.wav','rb').read(44)+fr
open(O+'\\sample.ape','wb').write(ape)
vlc=C.c_void_p(L.libvlc_new(2,(C.c_char_p*2)(b'--quiet',b'--no-video')))
def wav(name,ch,bits,rate,mask):
    n=rate*6; one=[int(math.sin(k*2*math.pi*440/rate)*.2*(1<<(bits-1))) for k in range(n)]
    d=b''.join(v.to_bytes(bits//8,'little',signed=True)*ch for v in one); a=ch*bits//8
    guid=bytes.fromhex('0100000000001000800000aa00389b71')
    f=struct.pack('<HHIIHHHHI',0xFFFE,ch,rate,rate*a,a,bits,22,bits,mask)+guid
    open(O+'\\'+name,'wb').write(b'RIFF'+struct.pack('<I',36+24+len(d))+b'WAVEfmt '+struct.pack('<I',40)+f+b'data'+struct.pack('<I',len(d))+d)
wav('mono.wav',1,16,22050,4); wav('surround.wav',6,16,44100,0x3f); wav('24bit.wav',2,24,96000,3)
jobs={'mp3':('mp3','raw',128),'m4a':('mp4a','avformat{mux=ipod}',128),'alac.m4a':('alac','avformat{mux=mov}',0),'aac':('mp4a','avformat{mux=adts}',128),'ogg':('vorb','ogg',128),'oga':('flac','ogg',0),'opus':('opus','ogg',96),
'wma':('wma2','asf',128),'wv':('WVPK','dummy',0),'flac.mka':('flac','avformat{mux=matroska}',0),'mp3.mka':('mp3','avformat{mux=matroska}',128),'opus.mka':('opus','avformat{mux=matroska}',96),'ac3.mka':('a52','avformat{mux=matroska}',192)}
def make(e):
    c,m,b=jobs[e]
    f=O+'\\sample.'+e
    md=C.c_void_p(L.libvlc_media_new_path(vlc,(O+'\\sample.wav').encode()))
    rate=48000 if c=='opus' else 44100
    opt=":sout=#transcode{acodec=%s,%schannels=%d,samplerate=%d}:std{access=file,mux=%s,dst='%s'}"%(c,'ab=%d,'%b if b else '',2,rate,m,f)
    L.libvlc_media_add_option(md,opt.encode())
    mp=C.c_void_p(L.libvlc_media_player_new_from_media(md)); L.libvlc_media_player_play(mp); 
    t=time.time()
    while L.libvlc_media_player_get_state(mp) not in(6,7) and time.time()-t<12: time.sleep(.05)
    done=L.libvlc_media_player_get_state(mp)==6
    L.libvlc_media_player_stop(mp) # finishes the file: an M4A is not complete before
    ok=done and os.path.exists(f) and os.path.getsize(f)>2000
    return None if ok else e
with concurrent.futures.ThreadPoolExecutor(5) as pool: bad=[e for e in pool.map(make,jobs) if e]
if bad: sys.exit('not made: '+', '.join(bad))
# an MP3 with a cover in front, as most have
pic=open(glob.glob(os.path.join(R0,'testdata','Music','**','*.jpg'),recursive=True)[0],'rb').read()
fr=b'\0image/jpeg\0\x03\0'+pic; ss=lambda n:bytes([(n>>21)&127,(n>>14)&127,(n>>7)&127,n&127])
tag=b'APIC'+struct.pack('>I',len(fr))+b'\0\0'+fr
open(O+'\\cover.mp3','wb').write(b'ID3\x03\0\0'+ss(len(tag))+tag+open(O+'\\sample.mp3','rb').read())
