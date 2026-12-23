using System.Collections.Generic;
using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using NAudio.Wave;
using NAudio.MediaFoundation;


// Passive tone stack. Solve the seven-node network once per knob change.
// Capacitors use trapezoidal Norton companions at 176.4 kHz.
sealed class StackNetwork {
 const int N=7;
 readonly double[,] a=new double[N,N+4], coeff=new double[4,4];
 readonly double[] g=new double[3],z=new double[3];
 readonly int[] pos={0,1,1},neg={2,3,4};
 int key=-1;
 void R(int i,int j,double r){
 double y=1/Math.Max(1,r);a[i,i]+=y;
 if(j>=0){a[j,j]+=y;a[i,j]-=y;a[j,i]-=y;}}
 public void Set(int m,int bass,int middle,int treble){
 int hash=((m*101+bass)*101+middle)*101+treble;if(hash==key)return;
 if(key/1030301!=m)Array.Clear(z,0,3);key=hash;Array.Clear(a,0,a.Length);
 bool clean=m==0;
 double rs=clean?38000:650;
 R(0,-1,rs);a[0,N]=1/rs;
 R(0,1,clean?100000:33000);
 double rb=(clean?250000:1000000)*Math.Pow(bass*.01,2.2);
 double rm=clean?10000:22000,rt=clean?250000:220000;
 R(2,6,rt*(1-treble*.01));R(3,6,rt*treble*.01);
 R(3,5,rb);R(5,4,clean?1:rm*(1-middle*.01));
 R(4,-1,rm*middle*.01);R(6,-1,1000000);
 g[0]=352800*(clean?250e-12:470e-12);
 g[1]=352800*(clean?100e-9:22e-9);
 g[2]=352800*(clean?47e-9:22e-9);
 for(int h=0;h<3;h++){
 R(pos[h],neg[h],1/g[h]);a[pos[h],N+1+h]=1;a[neg[h],N+1+h]=-1;}
 for(int i=0;i<N;i++){
 double inv=1/a[i,i];for(int k=i;k<N+4;k++)a[i,k]*=inv;
 for(int j=0;j<N;j++)if(j!=i){double q=a[j,i];for(int k=i;k<N+4;k++)a[j,k]-=q*a[i,k];}}
 for(int k=0;k<4;k++){
 coeff[0,k]=a[6,N+k];
 for(int h=0;h<3;h++)coeff[h+1,k]=2*g[h]*(a[pos[h],N+k]-a[neg[h],N+k]);}
 }
 double Dot(int i,double x){return coeff[i,0]*x+coeff[i,1]*z[0]+coeff[i,2]*z[1]+coeff[i,3]*z[2];}
 public double Tick(double x){
 double y=Dot(0,x),b=Dot(1,x)-z[0],c=Dot(2,x)-z[1],d=Dot(3,x)-z[2];
 z[0]=b;z[1]=c;z[2]=d;return y;}
}

// Static plate load line from a Koren 12AX7 model. Bias is solved at rest.
// A bypassed cathode holds the quiescent voltage, the cold stage follows current.
sealed class Valve {
 readonly double[] transfer=new double[8193];
 static double Plate(double input,double rk,double fixedBias){
 double lo=0,hi=.003;
 for(int it=0;it<32;it++){
 double i=(lo+hi)*.5,k=fixedBias<0?rk*i:fixedBias,p=Math.Max(0,300-100000*i-k);
 double vg=Math.Min(.18,input-k);
 double e=p/600*Math.Log(1+Math.Exp(600*(.01+vg/Math.Sqrt(300+p*p))));
 double current=2*Math.Pow(e,1.4)/1060;
 if(current>i)lo=i;else hi=i;}
 return 300-50000*(lo+hi);
 }
 public Valve(double rk,bool bypass){
 double rest=Plate(0,rk,-1),k=(300-rest)*rk/100000;
 for(int j=0;j<transfer.Length;j++)transfer[j]=(rest-Plate((j-4096)/256.0,rk,bypass?k:-1))/100;
 }
 public double Tick(double volts){
 double x=Math.Max(0,Math.Min(8191.999,volts*256+4096));int n=(int)x;
 return transfer[n]+(transfer[n+1]-transfer[n])*(x-n);}
}
sealed class PolePair {
 readonly double a,b,c,d,e;
 double p,q;
 public PolePair(double hz,double quality,double rate,int type=0){
 double w=2*Math.PI*hz/rate,co=Math.Cos(w),al=Math.Sin(w)/(2*quality),s=1/(1+al);
 d=-2*co*s;e=(1-al)*s;
 if(type==2){a=al*s;c=-a;b=0;}else{a=c=(1+(type==1?co:-co))*.5*s;b=type==1?-2*a:2*a;}
 }
 public double Tick(double x){double y=x*a+p;p=b*x-d*y+q;q=c*x-e*y;return y;}
}
sealed class Oversample {
 public double last;
 PolePair p=new PolePair(16400,.541196,176400),q=new PolePair(16400,1.30656,176400);
 public double Down(double x){return q.Tick(p.Tick(x));}
}
sealed class Speaker {
 PolePair hp,low,peak,cone,roll,edge;
 public Speaker(double resonance,double presence,double cut){
 hp=new PolePair(resonance*.8,.8,44100,1);low=new PolePair(resonance,1.55,44100,2);
 peak=new PolePair(presence,1.25,44100,2);edge=new PolePair(3700,2.3,44100,2);
 cone=new PolePair(cut,.8,44100);roll=new PolePair(cut,.58,44100);}
 public double Tick(double x){
 x=hp.Tick(x);x+=.64*low.Tick(x)+.46*peak.Tick(x)-.29*edge.Tick(x);
 return roll.Tick(cone.Tick(x));}
}

sealed class MatchFir {
 readonly double[] history=new double[1024];int index;
 public static readonly float[][] match=Enumerable.Range(0,6).Select(i=>Load("match"+i,385)).ToArray();
 public static readonly float[][] cabinet=new[]{"eminence","celestion","mesa"}.Select(n=>Load(n,896)).ToArray();
 public static float[] Load(string name,int count){
 byte[] raw=File.ReadAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Profiles",name+".f32"));
 if(raw.Length!=4*count)throw new InvalidDataException(name);
 float[] a=new float[count];Buffer.BlockCopy(raw,0,a,0,raw.Length);
 if(a.Any(v=>float.IsNaN(v)||float.IsInfinity(v)||Math.Abs(v)>64))throw new InvalidDataException(name);return a;}
 public double Run(double x,float[] h,int start){
 history[index]=x;double y=0;
 for(int k=start;k<h.Length;k++)y+=history[(index-k+start)&1023]*h[k];
 index=(index+1)&1023;return y;}
}
partial class Rig : IWaveProvider {
 public WaveFormat WaveFormat {get;private set;}
 public Engine fx=new Engine();
 public IWaveProvider input;public Desk.Kernel blockKernel;
 public volatile int[] order={5,6,7,8,9,10,0,11,12,13,14,15};
 public int[] mix=Enumerable.Repeat(100,16).ToArray();
 public volatile bool dry,bypass;
 public volatile int bpm=120;
 public long frames;
 byte[] clean=new byte[16384];
 double[] chorus=new double[44100],flange=new double[44100];
 public WaveFileWriter writer;
 public readonly object sync=new object();
 public int[] v={25,50,50,50,22,35,20,30,25,30,20,25,30,25,20,42};
 public bool[] on=new bool[16];
 public volatile int model,peak,inPeak;
 public volatile int trimDb;
 double trimSmooth=1;
 double env,gate,phase; int gateHold;bool openGate;
 readonly double[][] diffusion={new double[225],new double[341],new double[441],new double[556]};
 double[] decay=new double[4];
 
 int n;
 double[] notes={82.41,123.47,164.81,196,146.83,123.47,110,98};
 public int[] extra=Defaults();
 public static int[] Defaults(){
 int[] a=new int[80];
 Array.Copy(new[]{0,12,38,0,50,55,50,50,55,100,1,25,50,50,50,38,50,50,50,55,50,50,50},a,23);
 int[][] values={new[]{25,100},new[]{40,50,50},new[]{50,50},new[]{50,50},new[]{35,50,50},new[]{36,20},new[]{20,65,50},new[]{14,35,40},new[]{60,38,70},new[]{45,60,45},new[]{90,80,50}};
 for(int j=5;j<16;j++)for(int k=0;k<values[j-5].Length;k++)a[j+32+16*k]=values[j-5][k];
 return a;}
 double[] filter=new double[16],osc=new double[16];
 double comp,held;int hold;
 double Tone(int j,double x,int t){
 filter[j]+=.14*(x-filter[j]);
 return x+(t-50)*.018*(x-2*filter[j]);}
 double Sweep(int j){
 osc[j]+=(.08+extra[j+32]*extra[j+32]*(j==10?.0012:.00055))/44100;
 if(osc[j]>=1)osc[j]-=1;return osc[j];}
 static double Tap(double[] a,int p,double d){
 int k=(int)d;double f=d-k;int i=(p-k+a.Length)%a.Length;
 return a[i]*(1-f)+a[(i+a.Length-1)%a.Length]*f;}
 public static double Beats(int val){return new double[]{.25,.5,2.0/3,.75,1,1.5,2}[Math.Min(6,val*7/101)];}
 double[] echoes=new double[88200];
 double[][] comb={new double[1327],new double[1657],new double[1901],new double[2137]};
 double[] damp=new double[4];double[] pre=new double[5000];
 double Space(double x,int tone,int delay){
 int i=n%5000;pre[i]=x;double feed=pre[(i+5000-delay*44)%5000];double y=0;
 for(int k=0;k<4;k++){var line=comb[k];int pos=n%line.Length;
 double tail=line[pos];damp[k]+=(.045+.009*tone)*(tail-damp[k]);
 line[pos]=feed+damp[k]*decay[k];y+=damp[k];}
 y*=.25;
 for(int iDiff=0;iDiff<4;iDiff++){var line=diffusion[iDiff];int tap=n%line.Length;
 double z=line[tap]-.55*y;line[tap]=y+.55*z;y=z;}
 return y;}
 double springTone,flutter;
 readonly double[] tankA=new double[1523],tankB=new double[2161],springDiff=new double[397];

// Per-stage RC histories remain private to each rig. 4x interpolation and
// Butterworth decimation wrap the nonlinear sections, not the delay lines.
readonly StackNetwork stack=new StackNetwork();
static readonly Valve normal=new Valve(1500,true),lead=new Valve(2700,true),
 cold=new Valve(10000,false),hotValve=new Valve(820,false);
readonly Speaker[] speakers={new Speaker(91,2200,5600),new Speaker(113,1740,4650),new Speaker(106,2450,5150)};
readonly Oversample[] stages={new Oversample(),new Oversample(),new Oversample(),new Oversample()};
readonly double[] state=new double[64];
double LP(int id,double x,double k){return state[id]+=k*(x-state[id]);}
double HP(int id,double x,double k){return x-LP(id,x,k);}
double Preamp(double x,int m,double gain){
 x=HP(0,x,.00125);
 if(m==0){
 double first=normal.Tick(x*1.15);
 double eq=stack.Tick(first);
 double bright=HP(1,eq,.071);
 double w=gain*(.42+.58*gain);
 return normal.Tick(HP(2,eq+(extra[0]>=50?bright*.85*(1-w):0),.00075)*w*42);
 }
 double drive=gain*(.32+.68*gain);
 if(m==1){
 // High input through a bypassed first stage; Low feeds the cold stage directly.
 double first=lead.Tick(x+.85*HP(3,x,.015));
 double peak=first+.86*HP(4,first,.0253);
 double u=extra[9]>=50?peak*drive*25:drive*x*3.5;
 double clipped=cold.Tick(HP(5,u,.00165));
 double hot=hotValve.Tick(HP(6,clipped+.72*HP(7,clipped,.0253),.00165)*8);
 double follower=LP(8,Math.Tanh(hot*1.6),.46);
 return stack.Tick(follower)*extra[5]*.048;
 }
 double a=lead.Tick(HP(9,x,.004)*1.8);
 double b=normal.Tick(HP(10,a,.008)*drive*33);
 double c=normal.Tick(HP(11,LP(12,b,.31),.014)*5.2);
 double d=hotValve.Tick(HP(13,c,.005)*4.5);
 double e=normal.Tick(HP(14,LP(15,d,.235),.003)*3);
 return stack.Tick(e)*extra[8]*.061;
}
double Power(double x,int m){
 double lo=LP(16,x,.0039),edge=HP(17,x,.074);
 double h=m==0?.03:((m==1?extra[4]:extra[6])-40)*.014;
 x+=h*edge+(m==2?(extra[7]-35)*.018:0)*lo;
 // Simplified supply envelope and unequal push-pull halves.
 double level=LP(18,Math.Abs(x),.00013);
 double drive=x*(m==0?3.5:2.5)/(1+level*(m==1?.42:.2));
 double outp=.5*(Math.Tanh(drive+.13)-Math.Tanh(-drive*.975+.13));
 return HP(19,outp,.0008);
}
readonly Desk.Voice voice=new Desk.Voice();readonly MatchFir response=new MatchFir(),speakerIR=new MatchFir(),fuzzIR=new MatchFir();
 public volatile int profile;
 public volatile bool matchFuzz;
public volatile int pedalMode=2;
 static readonly float[][] measured=LoadPedals();
 static float[][] LoadPedals(){
 var h=new float[16][];
 foreach(int j in new[]{6,7,10,11,12,13,14})h[j]=MatchFir.Load("pedal"+j,257);
 return h;}
 readonly MatchFir[] correction=Enumerable.Range(0,16).Select(i=>new MatchFir()).ToArray();
 double crusherClock=1,slowSense;
 static double Junction(double x){return .5*(x+Math.Sqrt(x*x+.0009));}
 public static double CrushHz(int n){return 110*Math.Pow(44100.0/110,n*.01);}
 public static int Resolution(int n){return 1+(int)Math.Round(n*.23);}
 double Crush(double x,int bits,double step){
 if(crusherClock>=1){
 crusherClock-=1;
 double levels=(1<<bits)-1;
 held=2*Math.Round(.5*(Math.Max(-1,Math.Min(1,x))+1)*levels)/levels-1;
 if(Math.Abs(x)<1e-7)held=0;
 }
 crusherClock+=step;
 return held;}

 public int ProfileIndex(){return profile==0?-1:profile==2&&model!=0?(model==1?5:3):model;}
 double Head(double x){
 int slot=ProfileIndex();
 var eq=slot>=0?MatchFir.match[slot]:null;
 if(eq!=null)x*=eq[0];
 int m=model;var stage=stages[0];double y=0,gain=v[0]*.01;
 for(int k=1;k<=4;k++){
 double z=Preamp(stage.last+(x-stage.last)*(.25*k),m,gain);
 y=stage.Down(Power(z,m));}
 stage.last=x;
 if(m==0){
 double send=HP(20,y,.057);
 int a=n%tankA.Length,b=n%tankB.Length,d=n%springDiff.Length;
 double spread=springDiff[d]-.57*send;springDiff[d]=send+.57*spread;
 double tail=(tankA[a]+tankB[b])*.5;
 springTone+=.38*(tail-springTone);
 tankA[a]=spread+.72*tankB[b];tankB[b]=spread+.67*springTone;
 y+=springTone*extra[1]*.011;
 flutter+=(1.5+extra[2]*.085)/44100;if(flutter>=1)flutter-=1;
 double lamp=LP(21,.5+.5*Math.Sin(flutter*Math.PI*2),.0025);
 y*=1-extra[3]*.0096*lamp;
 }
 if(eq!=null)y=response.Run(y,eq,1);
 int cabinet=fx.cabinet;
 if(cabinet==7)return voice.Run(y,blockKernel??fx.desk.active);
 if(cabinet>=3)return speakerIR.Run(y,MatchFir.cabinet[cabinet==3?m:cabinet-4],0);
 return cabinet==0?speakers[m].Tick(y):fx.Filter(y);
}
// Antiparallel diode pair in parallel with the feedback resistor.
// Solve I=V/R+2*Is*sinh(V/nVt) by a monotone lookup in current space.
sealed class Diodes {
 readonly double[] lut=new double[4097];
 public Diodes(double resistance){
 for(int i=0;i<lut.Length;i++){
 double ma=i/4096.0;double a=0,b=1;
 for(int k=0;k<20;k++){double v=.5*(a+b);if(v/resistance+4e-9*Math.Sinh(v/.045)<ma*.001)a=v;else b=v;}
 lut[i]=.5*(a+b);}
 lut[0]=0;
 }
 public double Clip(double current){
 double x=Math.Min(4095.999,Math.Abs(current)*4096000);int n=(int)x;
 return Math.Sign(current)*(lut[n]+(lut[n+1]-lut[n])*(x-n));}
}
static readonly Diodes[] feedback=BuildFeedback();
static Diodes[] BuildFeedback(){
 var list=new Diodes[101];for(int i=0;i<=100;i++)list[i]=new Diodes(51000+5000*i);return list;}
static readonly Diodes muff=new Diodes(470000);
double Fuzz(double x){if(!matchFuzz)return Dirt(8,x);var h=MatchFir.match[4];return fuzzIR.Run(Dirt(8,x*h[0]),h,1);}
 double Dirt(int id,double x){
 var s=stages[id-6];double y=0;
 for(int k=1;k<=4;k++){
 double a=s.last+(x-s.last)*(.25*k);
 if(id==7){
 double band=HP(22,a,.02535);
 double u=a+feedback[v[7]].Clip(band/4700);
 double baseTone=LP(23,u,.02544);
 y=(baseTone+HP(24,baseTone,.056)*(extra[39]*.052))*extra[55]*.015;
 }else if(id==8){
 double u=LP(25,HP(26,a,.0014)*4.3,.115)*v[8]*.01;
 double c1=muff.Clip(HP(27,u,.0026)/18000);
 double c2=muff.Clip(HP(28,LP(29,c1,.055),.0026)/18000);
 double low=LP(30,c2,.01443),high=HP(31,c2,.05345);
 double tone=extra[40]*.01;
 y=(low*(1-tone)+high*tone)*extra[56]*.027;
 }else{
 double drive=HP(32,a,.002)*(1+extra[41]*.15);
 double split=Math.Tanh(drive);
 double doubled=pedalMode==2?Junction(split-.057)+Junction(-.995*split-.057)-2*Junction(-.057):Math.Max(0,split-.06)+Math.Max(0,-.985*split-.064);
 double oct=HP(33,doubled,.001);
 double u=split*(1-v[9]*.01)+oct*v[9]*.018;
 double l=LP(34,u,.044);
 y=(u+(extra[57]-50)*.018*(u-2*l))*extra[73]*.02;
 }
 y=s.Down(y);
 }
 s.last=x;return y;
}

public static void VerifyCircuits(){
 var stack=new StackNetwork();var inv=System.Globalization.CultureInfo.InvariantCulture;
 using(var w=new StreamWriter("network.csv")){
 w.WriteLine("model,bass,mid,treble,hz,dB");
 for(int m=0;m<3;m++)foreach(int[] setting in new[]{new[]{50,50,50},new[]{10,80,35},new[]{80,25,90},new[]{100,100,100},new[]{0,0,0}}){
 stack.Set(m,setting[0],setting[1],setting[2]);
 foreach(int hz in new[]{80,250,500,1000,3000,6000}){
 double sum=0;
 for(int n=0;n<52920;n++){double y=stack.Tick(Math.Sin(2*Math.PI*hz*n/176400));
 if(double.IsNaN(y)||Math.Abs(y)>10)throw new Exception("Unstable stack");if(n>=35280)sum+=y*y;}
 w.WriteLine(m+","+string.Join(",",setting)+","+hz+","+(10*Math.Log10(sum/8820)).ToString("F6",inv));}}}
 using(var perf=new StreamWriter("benchmark.txt")){
 for(int m=0;m<4;m++){
 var r=new Rig{model=Math.Min(2,m),profile=1,matchFuzz=true};r.fx.desk.model=r.model;r.fx.desk.Update();r.fx.cabinet=7;
 if(m==3)for(int j=5;j<16;j++)r.on[j]=true;
 byte[] block=new byte[256];for(int n=0;n<60;n++)r.Read(block,0,256);
 var clock=new System.Diagnostics.Stopwatch();var ms=new double[1000];int peak=0;
 for(int n=0;n<ms.Length;n++){
 clock.Restart();r.Read(block,0,256);clock.Stop();ms[n]=clock.Elapsed.TotalMilliseconds;
 peak=Math.Max(peak,r.peak);}
 Array.Sort(ms);
 perf.WriteLine("mode "+m+" : 128-frame compute ms median "+ms[500].ToString("F3",inv)+" p99 "+ms[990].ToString("F3",inv)+" max "+ms[999].ToString("F3",inv)+" peak "+peak+"%");
 }}
 }
 public Rig(){WaveFormat=new WaveFormat(44100,16,1);on[5]=true;}
 public int Read(byte[] b,int offset,int count){
 if(input!=null)input.Read(b,offset,count);
 double max=0,diPeak=0,trimTarget=Math.Pow(10,trimDb*.05);
 if(clean.Length<count)clean=new byte[count];
 stack.Set(model,v[1],v[2],v[3]);
 var chain=order;int echo=(int)(2646000.0/bpm*Beats(extra[45]));
 double release=1/(441+extra[37]*441.0),attack=1/(8+extra[38]*16.0);
 double tailGain=Math.Pow(.001,.04/(.15+extra[46]*.05));
 for(int c=0;c<4;c++)decay[c]=Math.Pow(tailGain,comb[c].Length/1764.0);
 double crushAlpha=1-Math.Exp(-6.2831853*180*Math.Pow(105,extra[63]*.01)/44100);
 int period=1+(100-extra[47])*(100-extra[47])/300;
 double crusherStep=CrushHz(extra[47])/44100;int crushBits=Resolution(v[15]);
 double quant=Math.Pow(2,Math.Round(1+v[15]*.14));
 double threshold=Math.Pow(10,-4+v[5]*.032);
 for(int i=offset;i<offset+count;i+=2){
 int t=n%14700;
 if(phase>Math.PI*2)phase-=Math.PI*2;phase+=Math.PI*2*notes[n/14700%8]/44100;
 double x=input==null&&!supplied?.25*Math.Exp(-t/6000.0)*Math.Min(1,t/80.0)*(Math.Sin(phase)+.42*Math.Sin(2*phase)+.22*Math.Sin(3*phase)):(short)(b[i]|b[i+1]<<8)/32768.0;
 fx.Analyze(x);diPeak=Math.Max(diPeak,Math.Abs(x));
 short raw=(short)Math.Max(-32768,Math.Min(32767,x*32768));
 clean[i-offset]=(byte)raw;clean[i-offset+1]=(byte)(raw>>8);
 
 int p=n%44100;
 trimSmooth+=.006*(trimTarget-trimSmooth);if(!bypass)x=fx.Reduce(x*trimSmooth);if(!bypass)foreach(int j in chain){
 if(j!=0&&!on[j]&&!fx.Boost(j,bpm)){
 if(j==11)chorus[p]=0;if(j==12)flange[p]=0;if(j==13)echoes[n%88200]=0;if(j==14){pre[n%5000]=0;for(int k=0;k<4;k++)comb[k][n%comb[k].Length]=0;}
 continue;}
 double before=x;var responseIR=pedalMode>0?measured[j]:null;double factor=responseIR==null?1:responseIR[0];
 switch(j){
 case 5:
 double sensed=Math.Abs(HP(35,x,.007));
 env=Math.Max(sensed,env*.998);
 if(env>threshold){openGate=true;gateHold=530;}
 else if(gateHold>0)gateHold--;
 else if(env<threshold*.63)openGate=false;
 slowSense+=.00026*(env-slowSense);
 double quick=pedalMode==2?Math.Min(6,Math.Max(.65,.45*slowSense/(env+threshold*.08))):1;
 gate+=((openGate?1:0)-gate)*(openGate?.05:release*quick);
 x*=1-(1-gate)*extra[53]*.01;break;
 case 6:
 double detected=Math.Abs(HP(36,x,.005));
 comp+=(detected-comp)*(detected>comp?attack:.00018);
 double control=1/Math.Sqrt(1+comp*comp*v[j]*v[j]*.091*factor);
 x=Tone(j,x*(1+v[j]*.031)*control,extra[54])*extra[70]*.02;break;
 case 7:case 9:x=Dirt(j,x*(j==7?factor:1));break;
 case 8:x=Fuzz(x);break;
 case 10:double triangle=1-4*Math.Abs(Sweep(j)-.5);
 x*=1-v[j]*.005*factor*(1+LP(37,triangle+(Math.Sign(triangle)-triangle)*extra[58]*.01,.096));break;
 case 0:x=Head(x);break;
 case 11:chorus[p]=LP(38,HP(39,x,.011),.64);
 double copy=Tap(chorus,p,700+v[j]*4*factor*Math.Sin(Sweep(j)*Math.PI*2));
 filter[j]+=(.035+extra[59]*.0095)*(copy-filter[j]);
 x+=LP(40,filter[j],.62)*extra[75]*.014;break;
 case 12:double center=(12+extra[76]*2)*factor;
 double jet=Tap(flange,p,center*(1+.0095*v[j]*Math.Sin(Sweep(j)*Math.PI*2)));
 jet=LP(41,HP(42,jet,.006),.71);
 flange[p]=Math.Tanh(x+jet*extra[60]*.0094);x+=jet*.68;break;
 case 13:int ep=n%echoes.Length;
 double repeat=echoes[(ep+echoes.Length-echo)%echoes.Length];
 filter[j]+=(.035+extra[77]*.0095)*(repeat-filter[j]);
 double wet=LP(43,HP(44,filter[j],.008),.72);
 echoes[ep]=Math.Round(16384*Math.Tanh(x+wet*v[j]*.0096))/16384;
 x+=wet*extra[61]*.012*factor;break;
 case 14:x+=Space(x,extra[62],extra[78])*v[j]*.014*factor;break;
 case 15:if(pedalMode==2)Crush(x,crushBits,crusherStep);else if(--hold<=0){hold=period;held=Math.Round(x*quant)/quant;}
 double ladder=Math.Tanh(held-.24*state[48]);
 for(int p4=45;p4<=48;p4++)ladder=LP(p4,ladder,crushAlpha);
 x=ladder*1.24*extra[79]*.02;break;
 }
 if(responseIR!=null){
 double corrected=correction[j].Run(x,responseIR,1);
 double level=j==11?extra[75]:j==13?extra[61]:j==14?v[14]:100;
 x+=Math.Min(1,level*.05)*(corrected-x);
 }
 x=before+(x-before)*mix[j]*.01;
 }
 if(!dry){short z=(short)(32000*Math.Tanh(x*v[4]*.01));clean[i-offset]=(byte)z;clean[i-offset+1]=(byte)(z>>8);}short s=fx.Mix(x,v[4],bpm);
 max=Math.Max(max,Math.Abs((int)s));b[i]=(byte)s;b[i+1]=(byte)(s>>8);
 n=(n+1)%117600000;
 }
 inPeak=(int)(diPeak*32768);peak=(int)(max/328);
 if(!paired)lock(sync)if(writer!=null){writer.Write(clean,0,count);frames+=count/2;}
 return count;
 }
}
class Loop:IWaveProvider{
 byte[] samples;int pos;
 public WaveFormat WaveFormat{get;private set;}
 public Loop(string path){
 using(var f=new WaveFileReader(path)){
 WaveFormat=f.WaveFormat;
 if(WaveFormat.Encoding!=WaveFormatEncoding.Pcm||WaveFormat.SampleRate!=44100||(WaveFormat.Channels<1||WaveFormat.Channels>2)||WaveFormat.BitsPerSample!=16||f.Length<WaveFormat.BlockAlign||f.Length%WaveFormat.BlockAlign!=0||f.Length>105840000L*WaveFormat.Channels)
 throw new Exception("Choose a mono or stereo 44.1 kHz 16-bit WAV up to 20 minutes long.");
 samples=new byte[f.Length];if(f.Read(samples,0,samples.Length)!=samples.Length)throw new IOException("Incomplete WAV");}}
 public int Read(byte[] b,int offset,int count){
 int left=count;while(left>0){int take=Math.Min(samples.Length-pos,left);
 Array.Copy(samples,pos,b,offset,take);pos=(pos+take)%samples.Length;offset+=take;left-=take;}return count;}
}
partial class GuitarBox:Form{
 Rig rig=new Rig();
 WaveInEvent mic; IWavePlayer output;
 ComboBox source=new ComboBox(),dest=new ComboBox(),amp=new ComboBox();
 Button play=new Button(),rec=new Button();
 Label status=new Label();
 ProgressBar level=new ProgressBar();
 Color gold=Color.FromArgb(255,183,86),panel=Color.FromArgb(39,44,51);
 T Put<T>(T c,string title,int x,int y,int w,int h) where T:Control{
 c.SetBounds(x,y,w,h);c.Text=title;c.ForeColor=Color.WhiteSmoke;c.BackColor=panel;Controls.Add(c);
 ButtonBase b=c as ButtonBase;if(b!=null){b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;}
 ComboBox cb=c as ComboBox;if(cb!=null){cb.DropDownStyle=ComboBoxStyle.DropDownList;cb.ForeColor=Color.Black;cb.BackColor=Color.WhiteSmoke;}return c;
 }
 string[] names="Amp Bass Middle Treble Master Gate Compressor Overdrive Fuzz Octave-Fuzz Tremolo Chorus Flanger Delay Reverb Crusher".Split(' ');
 Panel[] rows=new Panel[16];
 TrackBar[] amount=new TrackBar[16],blend=new TrackBar[16];
 CheckBox[] power=new CheckBox[16];
 NumericUpDown tempo=new NumericUpDown();
 ComboBox tap=new ComboBox();
 Button loadTake=new Button();
 string wave;
 int realDI;int silentIndex;int fileIndex=-1;
 void Arrange(int[] chain){
 for(int i=0;i<12;i++)rows[chain[i]].Top=265+i*30;
 rig.order=chain;
 }
 void MoveSlot(int j,int delta){
 int[] a=(int[])rig.order.Clone();int i=Array.IndexOf(a,j);
 if(i+delta<0||i+delta>=12)return;
 a[i]=a[i+delta];a[i+delta]=j;Arrange(a);
 }
 string Snapshot(bool all=false){
 Array.Copy(rig.v,0,rig.extra,11+4*rig.model,4);
 return String.Join(",",new[]{rig.model,rig.bpm}.Concat(rig.order).Concat(rig.v).Concat(rig.mix).Concat(rig.on.Select(x=>x?1:0)).Concat(rig.extra).Concat(all||fx.cabinet==7?fx.desk.Save():Enumerable.Empty<int>()));
 }
 static void CabTest(GuitarBox ui){
 var d=new Desk();
 int idx=0;for(int i=0;i<6;i++)for(int sp=0;sp<(i==1?4:6);sp++,idx++){d.choice=i;d.p[3]=sp;d.Update();
 var v=new Desk.Voice();for(int n=0;n<1125;n++)if(Math.Abs(v.Run(n==0?1:0,d.active)-(n<1024?Desk.data[idx*1024+n]:0))>1e-10)throw new Exception("IR "+i);}
 using(var win=new CabWindow(ui.fx.desk,ui.UseStudio)){win.Opacity=0;win.ShowInTaskbar=false;win.Show();Application.DoEvents();win.TestSpeakers();Application.DoEvents();using(var b=new Bitmap(win.Width,win.Height)){win.DrawToBitmap(b,win.ClientRectangle);b.Save("cab.png");}win.Close();}
 foreach(int stride in new[]{12,16,3}){int[] legacy=new int[1+6*stride];legacy[0]=4;legacy[1+4*stride+(stride==3?2:11)]=46;ui.Restore(String.Join(",",ui.Snapshot().Split(',').Take(142).Concat(legacy.Select(x=>x.ToString()))));if(ui.fx.desk.id!=4||ui.fx.desk.p[2]!=46)throw new Exception("Legacy cabinet");}
 ui.fx.desk.choice=5;ui.fx.desk.p[3]=4;ui.fx.desk.p[2]=37;string saved=ui.Snapshot();ui.fx.desk.choice=0;ui.Restore(saved);if(ui.fx.desk.id!=5||ui.fx.desk.p[3]!=4||ui.fx.desk.p[2]!=37)throw new Exception("Cab recall");ui.fx.desk.choice=6;ui.fx.desk.Update();
 for(int i=0;i<6;i++){
 var r=new Rig{model=1,profile=1,input=new Loop(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Marshall-DI.wav"))};
 r.on[5]=false;r.fx.cabinet=7;r.fx.desk.choice=i;r.fx.desk.Update();
 byte[] take=new byte[264600];r.Read(take,0,take.Length);File.WriteAllBytes("cab"+i+".pcm",take);}
 for(int j=0;j<6;j++){var demo=new Rig{model=1,profile=1,input=new Loop(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Marshall-DI.wav"))};demo.on[5]=false;demo.fx.cabinet=7;demo.fx.desk.choice=3;demo.fx.desk.p[3]=j;demo.fx.desk.Update();byte[] clip=new byte[264600];demo.Read(clip,0,clip.Length);File.WriteAllBytes("speaker"+j+".pcm",clip);}
 File.WriteAllText("cabtest.txt","34 speaker combinations passed");
 }
 void Restore(string s){
 var a=s.Trim().Split(',').Select(int.Parse).ToArray();
 int[] chain=a.Skip(2).Take(12).ToArray();
 if((a.Length!=62&&a.Length!=142&&a.Length!=215&&a.Length!=167&&a.Length!=161&&a.Length!=239)||a[0]<0||a[0]>2||a[1]<65||a[1]>220||!chain.OrderBy(x=>x).SequenceEqual(rig.order.OrderBy(x=>x))||a.Skip(14).Any(x=>x<0||x>100)||a.Skip(46).Take(16).Any(x=>x>1))throw new Exception("Invalid GuitarBox preset.");
 var settings=a.Length==62?Rig.Defaults():a.Skip(62).Take(80).ToArray();if(a.Length>=161){fx.desk.Load(a.Skip(142).ToArray());UseStudio();if(studio!=null&&!studio.IsDisposed)studio.RefreshDesk();}
 if(settings[10]==0)Array.Copy(Rig.Defaults(),settings,23);
 Array.Copy(settings,11,rig.extra,11,12);
 for(int t=0;t<10;t++)headBars[t].Value=settings[t];
 for(int i=32;i<80;i++)if(more[i]!=null)more[i].Value=settings[i];
 restoring=true; amp.SelectedIndex=a[0];restoring=false;tempo.Value=a[1];Arrange(chain);
 for(int j=0;j<16;j++){
 amount[j].Value=a[14+j];
 if(blend[j]!=null)blend[j].Value=a[30+j];
 if(j>=5)power[j].Checked=a[46+j]==1;
 }}
 void Factory(int k){
 Rig fresh=new Rig();fresh.model=new[]{0,0,1,2,0}[k];fresh.bpm=new[]{120,96,118,144,78}[k];
 foreach(int j in new[]{new int[0],new[]{6,11,14},new[]{7,14},new[]{6,7,13},new[]{10,11,13,14}}[k])fresh.on[j]=true;
 fresh.v[0]=new[]{25,18,38,58,22}[k];fresh.v[13]=k==4?68:32;
 fresh.v[14]=k==4?60:25;fresh.v[5]=k==3?55:35;fresh.v[4]=rig.v[4];
 fresh.mix[7]=60;fresh.mix[11]=72;
 Restore(String.Join(",",new[]{fresh.model,fresh.bpm}.Concat(fresh.order).Concat(fresh.v).Concat(fresh.mix).Concat(fresh.on.Select(x=>x?1:0))));
 }
 void Studio(){
 var bank=Put(new ComboBox(),"",24,116,183,28);
 bank.Items.AddRange(new string[]{"Studio clean","Chorus glass","Blues club","Tight lead","Ambient drift"});
 bank.SelectedIndex=0;bank.SelectionChangeCommitted+=delegate{Factory(bank.SelectedIndex);};
 Put(new Button(),"Save rig",215,114,86,30).Click+=delegate{
 using(var d=new SaveFileDialog{Filter="GuitarBox rig|*.gbox"})try{if(d.ShowDialog()==DialogResult.OK)File.WriteAllText(d.FileName,Snapshot());}catch(Exception e){MessageBox.Show(e.Message);}};
 Put(new Button(),"Open rig",306,114,86,30).Click+=delegate{
 using(var d=new OpenFileDialog{Filter="GuitarBox rig|*.gbox"})try{if(d.ShowDialog()==DialogResult.OK){Restore(File.ReadAllText(d.FileName));bank.SelectedIndex=-1;status.Text=d.FileName;}}catch(Exception e){MessageBox.Show(e.Message);}};
 var bypass=Put(new CheckBox(),"Bypass FX",400,114,110,30);bypass.CheckedChanged+=delegate{rig.bypass=bypass.Checked;};
 Put(tempo,"",518,116,65,28);tempo.Minimum=65;tempo.Maximum=220;tempo.Value=120;
 tempo.ValueChanged+=delegate{rig.bpm=(int)tempo.Value;};
 Put(new Label(),"BPM",588,118,44,23);
 Put(loadTake,"Loop WAV",640,114,106,30);
 loadTake.Click+=delegate{using(var d=new OpenFileDialog{Filter="GuitarBox WAV|*.wav"})try{
 if(d.ShowDialog()!=DialogResult.OK)return;
 var loaded=new Loop(d.FileName);wave=d.FileName;
 if(fileIndex>=0)source.Items.RemoveAt(fileIndex);
 fileIndex=source.Items.Add((loaded.WaveFormat.Channels==2?"Stereo":"Mono")+" / "+Path.GetFileName(wave));source.SelectedIndex=fileIndex;
 }catch(Exception e){MessageBox.Show(e.Message);}};
 Put(tap,"",755,116,161,28);tap.Items.AddRange(new string[]{"Rec / Processed","Rec / Clean DI"});tap.SelectedIndex=0;
 for(int k=0;k<5;k++){
 int j=k,x=24+j*180;
 var label=Put(new Label(),"",x,156,172,24);label.TextAlign=ContentAlignment.MiddleCenter;label.ForeColor=gold;
 var a=amount[j]=Put(new TrackBar(),"",x,180,172,36);a.TickStyle=TickStyle.None;a.Maximum=100;
 EventHandler update=delegate{rig.v[j]=a.Value;label.Text=(j==0?"Input":j==4?"Output":names[j])+"   "+a.Value;};
 a.ValueChanged+=update;a.Value=rig.v[j];update(null,null);
 }
 Put(new Label(),"   ROUTING      /      INPUT TO OUTPUT                     AMOUNT                                                 WET MIX",24,233,892,26).ForeColor=gold;
 foreach(int id in rig.order){
 int j=id;
 Panel row=rows[j]=Put(new Panel(),"",24,0,892,29);
 row.BackColor=j==0?Color.FromArgb(83,60,34):panel;
 Action<Control> add=c=>row.Controls.Add(c);
 var up=Put(new Button(),"▲",0,0,35,29);add(up);up.Click+=delegate{MoveSlot(j,-1);};
 var down=Put(new Button(),"▼",36,0,35,29);add(down);down.Click+=delegate{MoveSlot(j,1);};
 var sw=power[j]=Put(new CheckBox(),j==0?"AMP + CAB":names[j],75,0,160,29);add(sw);
 sw.Appearance=Appearance.Button;sw.TextAlign=ContentAlignment.MiddleCenter;sw.FlatAppearance.CheckedBackColor=j==0?Color.SaddleBrown:Color.Teal;
 sw.Checked=j==0||rig.on[j];sw.AutoCheck=j!=0;sw.CheckedChanged+=delegate{rig.on[j]=sw.Checked;};
 for(int h=0;h<2;h++){
 bool wet=h==1;int x=wet?572:242;
 if(j==0&&!wet){var hint=Put(new Label(),"  Use amp controls above",x,4,312,23);add(hint);continue;}
 var bar=Put(new TrackBar(),"",x,1,240,27);add(bar);bar.AutoSize=false;bar.Height=27;bar.Maximum=100;bar.TickStyle=TickStyle.None;
 var val=Put(new Label(),"",x+244,4,75,24);add(val);val.ForeColor=gold;
 if(wet)blend[j]=bar;else amount[j]=bar;
 EventHandler update=delegate{if(wet)rig.mix[j]=bar.Value;else rig.v[j]=bar.Value;
 val.Text=wet?bar.Value+"%":j==5?(-80+.64*bar.Value).ToString("0")+" dB":bar.Value.ToString();};
 bar.ValueChanged+=update;bar.Value=wet?rig.mix[j]:rig.v[j];update(null,null);
 }
 }
 Arrange(rig.order);
 }
 GuitarBox(){
 Text="GuitarBox   /   Studio 0.13";ClientSize=new Size(1180,831);AutoScaleMode=AutoScaleMode.Dpi;
 Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(19,22,27);FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
 Put(new Label(),"GuitarBox",24,16,230,50).Font=new Font("Segoe UI",23,FontStyle.Bold);Controls[0].BackColor=BackColor;Controls[0].ForeColor=gold;
 Put(level,"",265,9,287,5);
 var lr=Put(new Surface(),"",265,16,287,13);
 double[] inputPeaks=new double[2];
 lr.Paint+=(s,e)=>{for(int c=0;c<2;c++){
 float w=(float)Math.Max(0,Math.Min(1,1+Math.Log10(Math.Max(1,inputPeaks[c])/32768.0)/3));
 e.Graphics.FillRectangle(inputPeaks[c]>=32500?Brushes.OrangeRed:c==0?Brushes.Turquoise:Brushes.Wheat,0,c*7,287*w,5);}};
 tips.SetToolTip(lr,"Input level before trim. Top teal is left, bottom gold is right. Mono feeds both sides.");
 var inputLabel=Put(new Label(),"DI TRIM  dB",265,33,90,23);inputLabel.BackColor=BackColor;
 var trim=Put(new NumericUpDown(),"0",357,30,62,28);trim.Minimum=-18;trim.Maximum=18;
 trim.ValueChanged+=delegate{rig.trimDb=(int)trim.Value;};
 var readout=Put(new Label(),"Input   --",427,32,132,25);readout.BackColor=BackColor;
 tips.SetToolTip(trim,"Sets drive into the pedalboard and amp. Lower it for hot pickups.\nClean DI recordings stay unchanged. This setting follows your interface across presets.");
 tips.SetToolTip(readout,"Peak level before trim. If the input clips, reduce gain on the interface.");
 Put(play,"PLAY",575,18,160,42);play.BackColor=Color.Teal;
 Put(rec,"RECORD",748,18,168,42);rec.BackColor=Color.Firebrick;
 Put(source,"",24,80,300,30);source.Items.Add("Demo  /  Electric riff");
 for(int j=0;j<WaveIn.DeviceCount;j++)source.Items.Add("IN   "+WaveIn.GetCapabilities(j).ProductName);
 Put(dest,"",336,80,300,30);dest.Items.Add("OUT   Windows default");
 for(int j=0;j<WaveOut.DeviceCount;j++)dest.Items.Add("OUT   "+WaveOut.GetCapabilities(j).ProductName);
 Put(amp,"",648,80,268,30);amp.Items.AddRange(new string[]{"01   Glass clean","02   British crunch","03   High gain"});
 silentIndex=source.Items.Add("Tracks only / no input");realDI=source.Items.Add("Real DI / Marshall session");source.SelectedIndex=realDI;dest.SelectedIndex=amp.SelectedIndex=0; amp.SelectedIndexChanged+=delegate{if(!restoring)Array.Copy(rig.v,0,rig.extra,11+rig.model*4,4);rig.model=amp.SelectedIndex;fx.desk.model=rig.model;fx.desk.Update();if(studio!=null&&!studio.IsDisposed)studio.RefreshDesk();if(!restoring)for(int k=0;k<4;k++)amount[k].Value=rig.extra[11+4*rig.model+k];RefreshAmp();};
 Studio();Board();Tools();OutputLevel();tracked=tracked.Concat(new Control[]{trim,Controls.OfType<CheckBox>().First(c=>c.Text=="Bypass FX")}).ToArray();
 AutoScroll=true;MaximizeBox=true;FormBorderStyle=FormBorderStyle.Sizable;
 StartPosition=FormStartPosition.CenterScreen;
 Resize+=delegate{ResizeBoard();};
 Shown+=delegate{if(Height>Screen.FromControl(this).WorkingArea.Height||Width>Screen.FromControl(this).WorkingArea.Width)WindowState=FormWindowState.Maximized;ResizeBoard();};
 Put(status,"Hover for help. Drag or scroll knobs. Click a footswitch to toggle. Right-click for routing.",198,796,718,30);
 status.BackColor=BackColor;History();
 double heldPeak=0; Timer meter=new Timer();meter.Interval=45;meter.Tick+=delegate{for(int side=0;side<2;side++)inputPeaks[side]=output==null||feed==null?0:Math.Max(inputPeaks[side]*.88,feed.Drain(side));lr.Invalidate();heldPeak=Math.Max(inputPeaks[0],inputPeaks[1]);readout.ForeColor=heldPeak>32500?Color.OrangeRed:gold;readout.Text=heldPeak<2?"Input   --":heldPeak>32500?"Input   CLIP":"In  "+(20*Math.Log10(heldPeak/32768)).ToString("0.0")+" dBFS";if(rig.writer!=null)status.Text="REC    "+TimeSpan.FromSeconds(rig.frames/44100.0).ToString(@"mm\:ss")+"    /    "+target;level.Value=output==null?0:rig.peak;};meter.Start();
 play.Click+=delegate{if(output!=null)Stop();else Start();};
 rec.Click+=delegate{try{
 if(rig.writer!=null){Stop();return;}
 using(SaveFileDialog d=new SaveFileDialog{Filter="Wave audio|*.wav|MP3 audio|*.mp3",FileName="GuitarBox take"}){
 if(d.ShowDialog()!=DialogResult.OK)return;
 target=d.FileName;if(String.Equals(target,wave,StringComparison.OrdinalIgnoreCase))throw new Exception("Choose a different filename to preserve the source take.");
 if(output==null)Start();if(output==null)return;
 temp=Path.GetTempFileName();lock(rig.sync){rig.frames=0;rig.dry=tap.SelectedIndex==1;rig.writer=new WaveFileWriter(temp,new WaveFormat(44100,16,feed.channels));}recordTrack.Enabled=tap.Enabled=false;
 rec.Text="FINISH TAKE";status.Text="Recording    /    "+target;
 }}catch(Exception e){MessageBox.Show(e.Message);}};
 FormClosing+=delegate{Stop();};
 }
 string temp,target;
 void Start(){
 try{
 rig=new Rig{pedalMode=rig.pedalMode,profile=rig.profile,matchFuzz=rig.matchFuzz,trimDb=rig.trimDb,extra=rig.extra,on=rig.on,v=rig.v,model=rig.model,order=rig.order,mix=rig.mix,bpm=rig.bpm,bypass=rig.bypass};
 fx.desk.Update();rig.fx=fx;fx.Reset();
 if(source.SelectedIndex==realDI)rig.input=new Loop(Path.Combine(Root,"Marshall-DI.wav"));else if(source.SelectedIndex==silentIndex)rig.input=new BufferedWaveProvider(rig.WaveFormat);else if(source.SelectedIndex==fileIndex&&fileIndex>=0)rig.input=new Loop(wave);else
 if(source.SelectedIndex>0&&driver.SelectedIndex==0){
 var fmt=InputFormat(WaveIn.GetCapabilities(source.SelectedIndex-1).Channels);var queue=new BufferedWaveProvider(fmt){DiscardOnBufferOverflow=true,BufferDuration=TimeSpan.FromMilliseconds(120)};
 rig.input=queue;
 mic=new WaveInEvent{DeviceNumber=source.SelectedIndex-1,WaveFormat=fmt,BufferMilliseconds=10,NumberOfBuffers=3};
 mic.DataAvailable+=(s,e)=>queue.AddSamples(e.Buffer,0,e.BytesRecorded);mic.StartRecording();}
 if(driver.SelectedIndex>0){RunAsio();}else{
 output=new WaveOutEvent{DeviceNumber=dest.SelectedIndex-1,DesiredLatency=40,NumberOfBuffers=4};
 MakeFeed();output.Init(feed);}output.Play();inputMode.Enabled=driver.Enabled=false;play.Text="STOP";loadTake.Enabled=source.Enabled=dest.Enabled=false;status.Text=(feed.channels==2?"Stereo":"Mono")+" input   /   Stereo out   /   "+source.Text;
 }catch(Exception e){Stop();MessageBox.Show(e.Message);}
 }
 void Stop(){
 if(mic!=null){mic.Dispose();mic=null;}if(output!=null){output.Dispose();output=null;}feed=null;
 inputMode.Enabled=recordTrack.Enabled=driver.Enabled=true;play.Text="PLAY";tap.Enabled=loadTake.Enabled=source.Enabled=true;dest.Enabled=driver.SelectedIndex==0;status.Text="Stopped";
 if(rig.writer==null)return;
 try{
 lock(rig.sync){rig.writer.Dispose();rig.writer=null;}
 Save(temp,target);if(recordTrack.SelectedIndex>0)Import(recordTrack.SelectedIndex-1,temp);File.Delete(temp);status.Text="Saved    /    "+target;
 }catch(Exception e){MessageBox.Show(e.Message+"  WAV recovery file: "+temp);}
 rec.Text="RECORD";
 }
 static void Save(string wav,string path){
 if(Path.GetExtension(path).ToLower()==".mp3"){
 MediaFoundationApi.Startup();
 using(var reader=new WaveFileReader(wav))MediaFoundationEncoder.EncodeToMp3(reader,path,128000);
 }else File.Copy(wav,path,true);
 }
 [STAThread]static void Main(string[] args){
 Application.EnableVisualStyles();if(args.Length==1&&args[0]=="--test"){
 try{Rig.VerifyCircuits();using(var ui=new GuitarBox()){ui.Opacity=0;ui.ShowInTaskbar=false;ui.Show();Application.DoEvents();CabTest(ui);var realLoop=new Loop(Path.Combine(Root,"Marshall-DI.wav"));var realData=new byte[88200];realLoop.Read(realData,0,realData.Length);if(!realData.Any(v=>v!=0))throw new Exception("Missing real DI audio");
 for(int i=0;i<5;i++){ui.Factory(i);string snap=ui.Snapshot();ui.MoveSlot(0,1);ui.Restore(snap);if(ui.Snapshot()!=snap)throw new Exception("Recall");}
 byte[] phrase=new byte[235200];
 using(var demo=new WaveFileWriter("tones.wav",ui.rig.WaveFormat)){
 for(int k=0;k<5;k++){ui.Factory(k);ui.rig.Read(phrase,0,phrase.Length);demo.Write(phrase,0,phrase.Length);}}
 ui.Controls.OfType<ComboBox>().First(c=>c.Items.Contains("Ambient drift")).SelectedIndex=4;
 using(var bmp=new Bitmap(ui.Width,ui.Height)){ui.DrawToBitmap(bmp,new Rectangle(0,0,ui.Width,ui.Height));bmp.Save("studio.png");}
 for(int m=0;m<3;m++){
 ui.amp.SelectedIndex=m;Application.DoEvents();
 using(var bmp=new Bitmap(ui.Width,ui.Height)){ui.DrawToBitmap(bmp,new Rectangle(0,0,ui.Width,ui.Height));bmp.Save("head"+m+".png");}
 for(int k=0;k<ui.layouts[m].Length;k++){
 int id=ui.layouts[m][k],x=ui.AmpX(k);
 if(ui.Hit(x,137)!=id||ui.HelpFor(id).Length<20)throw new Exception("Amp help "+id);
 var bar=ui.ActiveBar(id);int old=bar.Value;
 ui.face.TestDrag(x,137,old>50?5:-5);
 if(bar.Value==old)throw new Exception("Amp drag "+id);bar.Value=old;
 ui.AdjustWheel(x,137,old>50?-120:120);
 if(bar.Value==old)throw new Exception("Amp wheel "+id);
 string saved=ui.Snapshot();bar.Value=old;ui.Restore(saved);if(ui.Snapshot()!=saved)throw new Exception("Amp recall");bar.Value=old;
 Func<int,byte[]> audio=value=>{Rig r=new Rig{model=m};r.extra[3]=40;
 if(id<5)r.v[id]=value;else r.extra[id-80]=value;
 var buffer=new byte[88200];r.Read(buffer,0,buffer.Length);return buffer;};
 if(audio(0).SequenceEqual(audio(100)))throw new Exception("Amp audio "+id);
 }}
 int checkedCount=0;
 for(int j=5;j<16;j++){
 for(int k=0;k<(j<5?1:ui.Count(j));k++){
 int id=j<5?j:ui.Slot(j,k);var pt=ui.LocationOf(j,k);var bar=ui.ActiveBar(id);int old=bar.Value;
 if(ui.Hit(pt.X,pt.Y)!=id||ui.HelpFor(id).Length<20)throw new Exception("Hit or tooltip "+id);
 ui.face.TestDrag(pt.X,pt.Y,old>50?5:-5);
 if(bar.Value==old)throw new Exception("Drag "+id);
 bar.Value=old;ui.AdjustWheel(pt.X,pt.Y,old>50?-120:120);
 if(bar.Value==old)throw new Exception("Wheel "+id);
 string snap=ui.Snapshot();bar.Value=old;ui.Restore(snap);
 if(ui.Snapshot()!=snap)throw new Exception("Recall "+id);
 bar.Value=old;checkedCount++;
 if(j>=5){
 Func<int,byte[]> render=value=>{Rig r=new Rig();r.on[5]=false;r.on[j]=true;r.v[5]=82;
 if(id<16)r.v[id]=value;else if(id<32)r.mix[j]=value;else r.extra[id]=value;
 var dataOut=new byte[132300];r.Read(dataOut,0,dataOut.Length);return dataOut;};
 if(render(10).SequenceEqual(render(90)))throw new Exception("No DSP difference "+id);
 }
 }}
 ui.Restore(String.Join(",",ui.Snapshot().Split(',').Take(62)));
 foreach(int effect in ids){ui.Reference(effect);if(!ui.rig.on[effect]||ui.rig.v[effect]!=settings[Array.IndexOf(ids,effect)][0])throw new Exception("Reference recall");}
 if(Rig.Resolution(0)!=1||Rig.Resolution(100)!=24||Math.Abs(Rig.CrushHz(100)-44100)>.01||Rig.CrushHz(0)!=110)throw new Exception("Crusher range");
 File.WriteAllText("controls.txt",checkedCount+" checked");
 ui.amp.SelectedIndex=0;ui.amount[1].Value=28;ui.amp.SelectedIndex=1;ui.amount[1].Value=72;
 ui.amp.SelectedIndex=0;if(ui.amount[1].Value!=28)throw new Exception("Channel memory");
 ui.ClientSize=new Size(1180,690);Application.DoEvents();
 using(var bmp=new Bitmap(ui.Width,ui.Height)){ui.DrawToBitmap(bmp,new Rectangle(0,0,ui.Width,ui.Height));bmp.Save("compact.png");}
 ui.ClientSize=new Size(1180,831);Application.DoEvents();ui.Import(0,"tones.wav");ui.Edit(true);ui.power[6].Checked=false;ui.MidiMessage(21,127);if(!ui.rig.on[6])throw new Exception("MIDI mapping");
 ui.face.Hide();if(!ui.rows[5].Visible)throw new Exception("Routing view");
 ui.face.Show();if(ui.rows[5].Visible)throw new Exception("Board view");
 File.WriteAllText("devices.txt",ui.source.Items.Count+" / "+ui.dest.Items.Count);} Rig a=new Rig();byte[] data=new byte[88200];
 using(a.writer=new WaveFileWriter("test.wav",a.WaveFormat)){
 for(int i=0;i<16;i++){a.on[i]=true;a.model=i%3;a.Read(data,0,data.Length);if(a.peak==0)throw new Exception("Silent");}}
 var loop=new Loop("test.wav");var test=new Rig{input=loop,dry=true,model=2,trimDb=12};
 using(test.writer=new WaveFileWriter("clean.wav",test.WaveFormat)){for(int i=0;i<17;i++)test.Read(data,0,data.Length);}
 if(!File.ReadAllBytes("clean.wav").Skip(46).SequenceEqual(File.ReadAllBytes("test.wav").Skip(46).Concat(File.ReadAllBytes("test.wav").Skip(46).Take(88200))))throw new Exception("Loop DI mismatch");
 Engine check=new Engine();
 for(int i=0;i<4096;i++)check.Analyze(.25*Math.Sin(i*2*Math.PI*82.407/44100));
 if(!check.Tune().StartsWith("E2"))throw new Exception(check.Tune());
 check.mains=60;double residual=0;
 for(int i=0;i<44100;i++){double v=check.Reduce(Math.Sin(i*2*Math.PI*60/44100));if(i>33000)residual+=v*v;}
 if(residual>1)throw new Exception("Hum");
 Audio.Write("ir.wav",new float[]{.5f,.25f});check.LoadIR("ir.wav");if(check.Filter(1)<1||check.Filter(0)<.5)throw new Exception("IR");
 check.tracks[1].clip=new Clip(Audio.Read("test.wav"),1);check.tracks[1].delay=2;
 if(check.tracks[1].Sample(800,false)!=0||check.tracks[1].Sample(985,false)==0)throw new Exception("Track timing");
 check.autoPedal=7;check.drums=true;check.click=true;
 if(!check.Boost(7,120))throw new Exception("FX on");
 double volume=0;for(int i=0;i<6000;i++)volume+=Math.Abs(check.Mix(0,0,120));
 if(volume==0||check.Boost(7,120))throw new Exception("FX timing");
 var groove=new Rig{bpm=90};groove.fx.drums=true;groove.fx.autoPedal=7;groove.on[11]=true;groove.on[14]=true;
 using(var session=new WaveFileWriter("groove.wav",groove.WaveFormat)){byte[] bar=new byte[235200];for(int i=0;i<4;i++){groove.Read(bar,0,bar.Length);session.Write(bar,0,bar.Length);}}
 using(var examples=new WaveFileWriter("amplifiers.wav",groove.WaveFormat)){
 for(int m=0;m<3;m++){
 var head=new Rig{model=m};head.v[0]=new[]{30,38,55}[m];byte[] clip=new byte[235200];
 head.Read(clip,0,clip.Length);examples.Write(clip,0,clip.Length);examples.Write(new byte[22050],0,22050);}}
 using(var probe=new GuitarBox()){probe.Opacity=0;probe.ShowInTaskbar=false;probe.Show();Application.DoEvents();probe.Test13();probe.Close();}File.WriteAllText("studio-tests.txt",check.Tune()+" residual "+residual+" ASIO "+AsioOut.GetDriverNames().Length+" MIDI "+NAudio.Midi.MidiIn.NumberOfDevices);
 Save("test.wav","test.mp3");
 using(var m=new Mp3FileReader("test.mp3"))File.WriteAllText("result.txt",m.TotalTime.ToString());
 }catch(Exception e){File.WriteAllText("result.txt",e.ToString());}return;}
 Application.Run(new GuitarBox());
 }
}



class Surface:Panel{public void TestDrag(int x,int y,int dy){OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,x,y,0));OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,x,y+dy,0));OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,x,y+dy,0));}public Surface(){DoubleBuffered=true;}}
partial class GuitarBox : IMessageFilter {
 int wheelId=-1,carry;
 bool AdjustWheel(int x,int y,int delta){
 int id=Hit(x,y);
 if(id<0||id>=96)return false;
 if(wheelId!=id){carry=0;wheelId=id;}
 carry+=delta;int ticks=carry/120;carry%=120;
 var b=ActiveBar(id);
 b.Value=ToggleId(id)&&ticks!=0?(ticks>0?100:0):Math.Max(0,Math.Min(100,b.Value+ticks*((ModifierKeys&Keys.Shift)!=0?1:2)));
 HoverAt(-1);HoverAt(id);face.Invalidate();return true;
 }
 public bool PreFilterMessage(ref Message msg){
 if(HistoryKey(msg))return true;
 if(msg.Msg!=0x20a||Form.ActiveForm!=this||!face.Visible)return false;
 var p=face.PointToClient(Cursor.Position);
 return face.ClientRectangle.Contains(p)&&AdjustWheel(p.X,BoardY(p.Y),(short)(msg.WParam.ToInt64()>>16));
 }
 void Dial(Graphics g,int id,int x,int y,Color ink){
 int v=ActiveBar(id).Value;
 using(var pen=new Pen(ink,1.2f)){
 for(int i=0;i<=10;i++){
 double a=(i-5)*.47;float dx=(float)Math.Sin(a),dy=-(float)Math.Cos(a);
 g.DrawLine(pen,x+dx*17,y+dy*17,x+dx*20,y+dy*20);}}
 using(var shadow=new SolidBrush(Color.FromArgb(110,0,0,0)))g.FillEllipse(shadow,x-15,y-13,32,33);
 using(var bevel=new System.Drawing.Drawing2D.LinearGradientBrush(new Point(x,y-16),new Point(x+4,y+16),Color.FromArgb(178,179,176),Color.Black))
 g.FillEllipse(bevel,x-16,y-16,32,32);
 g.FillEllipse(Brushes.Black,x-15,y-15,30,30);
 using(var top=new System.Drawing.Drawing2D.LinearGradientBrush(new Point(x-9,y-12),new Point(x+9,y+12),Color.FromArgb(65,65,68),Color.FromArgb(10,10,12)))
 g.FillEllipse(top,x-13,y-13,26,26);
 double angle=(v-50)*.047;
 float ax=(float)Math.Sin(angle),ay=-(float)Math.Cos(angle);
 using(var mark=new Pen(Color.Ivory,2.4f))g.DrawLine(mark,x+ax*3,y+ay*3,x+ax*14,y+ay*14);
 if(hot==id||knob==id)g.DrawEllipse(Pens.White,x-16,y-16,32,32);
 }

 Surface face;
 static string Root=AppDomain.CurrentDomain.BaseDirectory;
 int knob=-1,origin,baseValue;
 int[] centers={417,598,774,950,1127};
 ToolTip tips=new ToolTip{InitialDelay=600,ReshowDelay=350,AutoPopDelay=14000,ShowAlways=true};
 Timer hover=new Timer{Interval=600};
 int hot=-1;
  
 TrackBar[] more=new TrackBar[80];
 string[][] labels={
 new[]{"Decay","Damp"},new[]{"Attack","Tone","Level"},new[]{"Tone","Level"},new[]{"Tone","Volume"},
 new[]{"Fuzz","Tone","Level"},new[]{"Rate","Wave"},new[]{"Rate","EQ","Level"},new[]{"Rate","Resonance","Manual"},
 new[]{"Time","Level","Tone"},new[]{"Time","Tone","Pre-delay"},new[]{"Rate","Filter","Level"}};
 string[][] details={
 new[]{"Sets the base closing time. Full mode closes faster after abrupt stops and slower on sustained notes.","How far the gate turns down quiet input. At maximum it closes completely."},
 new[]{"Higher settings let more of the pick attack through before compression starts.","Turn clockwise to emphasize the pick and reduce bass.","Sets the compressed output. Match the volume with the pedal switched off."},
 new[]{"Balances low and high frequencies after soft clipping. Turn up for more bite.","Sets how strongly the overdrive pushes the following stage."},
 new[]{"Turn down to soften the top end of the fuzz or up for more edge.","Sets the output after clipping and tone shaping."},
 new[]{"Adds distortion before the octave circuit. Try single notes with a neck pickup.","Turn down for a softer octave or up for a sharper edge.","Controls the output of the octave and fuzz combination."},
 new[]{"Sets the speed of the volume pulses.","Morphs smooth triangular pulses into abrupt square-wave chops."},
 new[]{"Sets the speed of the pitch movement.","Filters the delayed copy. Higher settings make the shimmer brighter.","Sets the volume of the moving copy alongside the original guitar."},
 new[]{"Sets the speed of the sweep.","Resonance feeds the delayed sound back into the flanger for a stronger jet sound.","Moves the center of the sweep. Higher settings give a longer base delay."},
 new[]{"Selects an echo subdivision from a sixteenth to a half note. BPM sets the beat length.","Sets echo volume independently of the number of repeats.","Turn down for darker repeats or up for a clearer echo."},
 new[]{"Sets how long reflections take to fade.","Turn down to damp high frequencies in the reflections.","Sets the gap between the played note and the start of the reflections."},
 new[]{"Lower the sample rate for a stepped, metallic sound.","Cuts high frequencies after crushing. Turn up for more digital edge.","Sets the output level after filtering."}};
 int Count(int j){return labels[j-5].Length+2;}
 int Slot(int j,int k){if(j==12){if(k==2)k=3;else if(k==3)k=2;}return j+16*(k==0?0:k==Count(j)-1?1:k+1);}
 string Title(int id){return id<16?param[id]:id<32?"Wet mix":labels[id%16-5][id/16-2];}
 string Reading(int id){
 int v=ActiveBar(id).Value;
 switch(id){
 case 5:return (-80+.64*v).ToString("0")+" dB";
 case 15:return (rig.pedalMode==2?Rig.Resolution(v):1+Math.Round(1+v*.14))+" bit";
 case 37:return (10+10*v)+" ms";
 case 38:return ((8+v*16)/44.1).ToString("0.0")+" ms";
 case 42:case 43:case 44:return (.08+v*v*(id==42?.0012:.00055)).ToString("0.00")+" Hz";
 case 45:return new[]{"1/16","1/8","1/4 triplet","1/8 dot","1/4","1/4 dot","1/2"}[v*7/101]+" ("+Math.Round(60000*Rig.Beats(v)/rig.bpm)+" ms)";
 case 46:return (.15+v*.05).ToString("0.00")+" s";
 case 47:return (rig.pedalMode==2?Math.Round(Rig.CrushHz(v)):44100/(1+(100-v)*(100-v)/300))+" Hz";
 case 78:return v+" ms";
 default:return v+(id>=16&&id<32?"%":"");}}
 bool restoring;
 Bitmap canvas;
 void ResizeBoard(){
 if(face==null||face.IsDisposed||WindowState==FormWindowState.Minimized)return;
 int height=Math.Max(490,Math.Min(642,ClientSize.Height-154));
 if(face.Height!=height){face.Height=height;face.Invalidate();}
 }
 int BoardY(int y){return (int)Math.Round(y*642.0/face.Height);}
 TrackBar[] headBars=new TrackBar[10];
 int[][] layouts={new[]{80,0,3,2,1,81,82,83},new[]{84,1,2,3,85,0,89},new[]{0,1,2,3,88,86,87}};
 string[] extraNames={"Bright","Reverb","Speed","Intensity","Presence","Master","Presence","Resonance","Volume","Input"};
 string[] explainAmp={
 "Adds sparkle to the top end, especially at low volume. Click to switch it on or off.",
 "Blends a spring-style reverb into this amp before the cabinet. Turn down for a dry sound.",
 "Sets the pulse speed in Hz. Turn up Intensity to hear the tremolo.",
 "Sets how deeply the volume pulses. At zero the tremolo is off.",
 "Adds upper-frequency bite after preamp clipping. Lower it to smooth a sharp attack.",
 "Drives the simulated power stage. Lower Master and raise Preamp for crunch at a lower level.",
 "Adjusts the upper edge of the distorted signal after clipping. Turn down if palm mutes sound fizzy.",
 "Changes low-end weight after distortion. Raise it for thump or lower it for tighter rhythm playing.",
 "Sets the high-gain channel level independently of its distortion.",
 "Selects input sensitivity. High pushes the preamp harder. Low gives more clean headroom."};
 bool ToggleId(int id){return id==80||id==89;}
 string AmpTitle(int id){
 if(id>=80)return extraNames[id-80];
 if(id==0)return rig.model==0?"Volume":rig.model==1?"Preamp":"Gain";
 if(id==4)return "Output";
 return rig.model==2?new[]{"","Low","Mid","High"}[id]:names[id];}
 string AmpHelp(int id){
 int v=ActiveBar(id).Value;
 string value=id==80?(v>=50?"On":"Off"):id==89?(v>=50?"High":"Low"):id==82?(1.5+v*.085).ToString("0.0")+" Hz":(v*.1).ToString("0.0");
 string tip=id>=80?explainAmp[id-80]:id!=0?help[id]:new[]{"Sets the clean channel level. Higher settings introduce soft breakup.","High drives the first gain stages and cold clipper. Low bypasses the first stage.","Drives cascaded tube stages before the tone stack. Reduce for clearer chords."}[rig.model];
 return AmpTitle(id)+"   "+value+"\n"+tip;}
 int AmpX(int index){return 46+(2*index+1)*800/(2*layouts[rig.model].Length);}
 void RefreshAmp(){
 HoverAt(-1);knob=-1;
 for(int i=0;i<5;i++)tips.SetToolTip(amount[i],AmpHelp(i));
 face.Invalidate();}
 void OutputLevel(){
 var label=Put(new Label(),"",938,663,222,28);label.ForeColor=gold;
 var volume=Put(new TrackBar(),"",938,691,222,42);volume.Maximum=100;volume.TickFrequency=10;
 volume.ValueChanged+=delegate{amount[4].Value=volume.Value;};
 EventHandler read=delegate{volume.Value=rig.v[4];label.Text="GUITAR OUTPUT     "+rig.v[4]+"%";};
 amount[4].ValueChanged+=read;read(null,null);
 tips.SetToolTip(volume,help[4]);

 }
 void PaintAmp(Graphics g,Image img){
 int m=rig.model;
 g.DrawImage(img,new Rectangle(0,0,892,196),0,m*342,1536,339,GraphicsUnit.Pixel);
 Color ink=m==1?Color.Black:Color.WhiteSmoke;
 var ids=layouts[m];
 using(var f=new Font("Segoe UI",8.5f,FontStyle.Bold))
 for(int i=0;i<ids.Length;i++){
 int id=ids[i],x=AmpX(i);
 if(ToggleId(id)){
 bool up=ActiveBar(id).Value>=50;
 g.FillEllipse(Brushes.Silver,x-13,124,26,26);
 g.FillEllipse(Brushes.Black,x-11,126,22,22);
 using(var pen=new Pen(Color.DarkGray,7))g.DrawLine(pen,x,137,x,up?125:149);
 g.FillEllipse(Brushes.WhiteSmoke,x-4,up?121:145,8,8);
 g.FillEllipse(up?Brushes.LimeGreen:Brushes.DimGray,x+20,133,8,8);
 }else{
 Dial(g,id,x,137,ink);
 if(m!=0){
 using(var cap=new System.Drawing.Drawing2D.LinearGradientBrush(new Point(x-10,127),new Point(x+10,147),m==1?Color.LemonChiffon:Color.Silver,m==1?Color.DarkGoldenrod:Color.FromArgb(45,46,49)))g.FillEllipse(cap,x-11,126,22,22);
 double a=(ActiveBar(id).Value-50)*.047;
 using(var line=new Pen(m==1?Color.Black:Color.DarkRed,2.6f))g.DrawLine(line,x,137,x+(int)(14*Math.Sin(a)),137-(int)(14*Math.Cos(a)));
 }}
 string label=id==89?(ActiveBar(id).Value>=50?"High input":"Low input"):AmpTitle(id);
 TextRenderer.DrawText(g,label,f,new Rectangle(x-49,158,98,18),ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPadding);
 }}
 int Pitch(int j){return j<11?148:178;}
 int RowShift(int j){return j<11?-36:186;}
 Point LocationOf(int j,int k){
 if(j<5)return new Point(AmpX(Array.IndexOf(layouts[rig.model],j)),137);
 int top=Count(j)-2;
 int row=k<top?0:1;
 int num=row==0?top:2;
 int width=Pitch(j);
 return new Point((j-(j<11?5:11))*width+5+(width-10)*(2*(k-top*row)+1)/(2*num),298+row*68+RowShift(j));}
 int Hit(int x,int y){
 if(y>=198&&x>=0&&x<892){
 int j=y<420?5+x/148:11+x/178;
 if((y<420&&j>10)||j>15)return -1;
 int ry=y-RowShift(j);
 if(ry<258||ry>=397)return j+96;
 for(int k=0;k<Count(j);k++){Point pt=LocationOf(j,k);if(Math.Abs(pt.X-x)<=(Pitch(j)-10)/(k<Count(j)-2?Count(j)-2:2)/2&&y>=pt.Y-38&&y<pt.Y+30)return Slot(j,k);}
 return -1;}
 if(y>=112&&y<180)for(int i=0;i<layouts[rig.model].Length;i++)if(Math.Abs(x-AmpX(i))<44)return layouts[rig.model][i];
 return -1;}
string[] param={"Gain","Bass","Middle","Treble","Master","Threshold","Sustain","Drive","Sustain","Octave","Depth","Depth","Depth","Feedback","Level","Bits"};
 string[] help={
 "Adjust the channel drive. Use DI Trim to change input sensitivity.",
 "Boosts or cuts low frequencies. Turn up for a fuller bottom end.",
 "Controls the midrange. Turn up for more presence or down for a scooped sound.",
 "Controls high frequencies. Turn up for more bite or down to soften harsh notes.",
 "Sets the guitar output level after the effects. Backing tracks have separate levels.",
 "Mutes quiet input between notes. Raise the threshold until the hiss stops. Lower it if notes cut off.",
 "Reduces loud peaks more than quiet notes. Raise Sustain for a more even attack.",
 "Softly clips the signal for a gritty sound. Raise Drive for more saturation.",
 "Clips the signal sharply. Raise Sustain for a denser, buzzing distortion.",
 "Blends in a rectified octave above the note. Turn up for more octave and less original pitch.",
 "Pulses the volume at a steady rate. Raise Depth for stronger volume dips.",
 "Adds a shifting, slightly delayed copy for a thicker sound. Raise Depth for more pitch movement.",
 "Blends a very short moving delay with the guitar. Raise Depth for a stronger sweeping sound.",
 "Feeds echoes back into the delay. Raise Feedback for more repeats.",
 "Adds short reflections for a room sound. Raise Level for a more pronounced tail.",
 "Sets bit depth. Turn down to reduce resolution and add gritty steps."};
 static readonly int[][] settings={
 new[]{50,40,50,50},new[]{100,50,50,0},new[]{80,43,50,0},new[]{100,59,65,50},
 new[]{100,59,50,40},new[]{60,60,50,50},new[]{100,45,60,12}};
static readonly int[] ids={6,7,10,11,12,13,14};
 static readonly string[] devices={"Flamma Analog Comp","Ibanez Tube Screamer Mini","Mooer Trelicopter","BOSS CE-3","Mooer E-Lady","Line 6 DL4 Digital Delay","Orange CR60 Plate"};
 void Reference(int j){
 int n=Array.IndexOf(ids,j);if(n<0)return;
 amount[j].Value=settings[n][0];blend[j].Value=100;
 for(int k=0;k<labels[j-5].Length;k++)more[j+32+16*k].Value=settings[n][k+1];
 if(j==13)tempo.Value=120;
 power[j].Checked=true;
 status.Text=devices[n]+" settings loaded"+(rig.pedalMode==0?" / Choose 7 matched or 7 + 3 to apply the profile.":"");
 }
 string HelpFor(int code){
 if(code<5||(code>=80&&code<96))return AmpHelp(code);
 int j=code%16;
 if(code>=96){
 int n=Array.IndexOf(ids,j);
 string src=n>=0?devices[n]+"  /  Shift-click to load settings"+(j==13?" and set 120 BPM":""):j==8?"Big Muff calibration is controlled separately.":"Behavior model. No recorded hardware pair.";
 return names[j]+"  /  "+(rig.on[j]?"On":"Off")+"\n"+src+"\nClick to switch this pedal on or off.";}
 if(code>=32)return names[j]+"  /  "+Title(code)+"  "+Reading(code)+"\n"+details[j-5][code/16-2];
 bool wet=code>=16;
 string title=j==0?(wet?"Amp + cabinet":"Gain"):names[j];
 string value=Reading(j);
 if(wet)return title+"  /  Wet mix "+rig.mix[j]+"%\nBlend the processed sound with the signal entering this stage.\n0% passes the input unchanged. 100% uses the full effect.";
 return title+(j<5?"  "+value:"  /  "+param[j]+" "+value)+"\n"+help[j];
 }
 void HoverAt(int id){
 if(hot==id)return;
 hover.Stop();tips.Hide(face);hot=id;face.Invalidate();
 if(id>=0)hover.Start();
 }
 void Explain(){
 hover.Tick+=delegate{hover.Stop();if(hot<0||!face.Visible)return;
 var p=face.PointToClient(Cursor.Position);
 if(Hit(p.X,BoardY(p.Y))==hot)tips.Show(HelpFor(hot)+(hot>=96?"":ToggleId(hot)?"\nClick or scroll to switch.":hot<80&&hot%16>=5?"\nDrag or scroll a knob. Click the footswitch to turn the pedal on or off.":"\nDrag vertically or scroll to adjust."),face,Math.Min(385,Math.Max(0,p.X-160)),Math.Max(0,p.Y-95),14000);};
 face.MouseLeave+=delegate{HoverAt(-1);};face.VisibleChanged+=delegate{HoverAt(-1);};
 for(int i=0;i<16;i++){
 int j=i;Action refresh=delegate{
 tips.SetToolTip(amount[j],HelpFor(j));amount[j].AccessibleName=names[j]+" "+param[j];
 if(j>=5)tips.SetToolTip(power[j],HelpFor(j));
 if(blend[j]!=null){tips.SetToolTip(blend[j],HelpFor(j+16));blend[j].AccessibleName=names[j]+" wet mix";}};
 refresh();amount[j].ValueChanged+=delegate{refresh();};
 if(blend[j]!=null)blend[j].ValueChanged+=delegate{refresh();face.Invalidate();};
 }
 FormClosed+=delegate{hover.Dispose();tips.Dispose();};
 }
 TrackBar ActiveBar(int id){return id>=80?headBars[id-80]:id>=32?more[id]:id>=16?blend[id-16]:amount[id];}
 void Board(){
 var amps=Image.FromFile(Path.Combine(Root,"amps.png"));
 var photo=Image.FromFile(Path.Combine(Root,"rig.png"));
 face=Put(new Surface(),"",24,151,892,642);face.BackColor=Color.FromArgb(12,12,12);
 var rack=Controls.Cast<Control>().Where(c=>c!=face&&c.Top>=150&&c.Top<630&&c.Left<930).ToArray();
 face.VisibleChanged+=delegate{foreach(var c in rack)c.Visible=!face.Visible;};
 foreach(var c in rack)c.Visible=false;
 for(int i=5;i<=15;i++)for(int k=2;k<Count(i);k++){
 int id=i+16*k;var bar=more[id]=new TrackBar{Maximum=100,Value=rig.extra[id]};
 bar.ValueChanged+=delegate{rig.extra[id]=bar.Value;face.Invalidate();};}
 for(int i=0;i<10;i++){int index=i;var bar=headBars[i]=new TrackBar{Maximum=100,Value=rig.extra[i]};
 bar.ValueChanged+=delegate{rig.extra[index]=bar.Value;face.Invalidate();};}
 face.BringToFront();Explain();Application.AddMessageFilter(this);FormClosed+=delegate{Application.RemoveMessageFilter(this);};
 face.Paint+=(s,e)=>{
 if(canvas==null)canvas=new Bitmap(892,642,System.Drawing.Imaging.PixelFormat.Format24bppRgb);
 using(var g=Graphics.FromImage(canvas)){
 g.Clear(face.BackColor);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
 PaintAmp(g,amps);
 using(var f=new Font("Segoe UI",8f,FontStyle.Bold))
 using(var small=new Font("Segoe UI",7.5f,FontStyle.Bold))
 for(int j=5;j<16;j++){
 int WidthPer=Pitch(j),StartPedal=j<11?5:11;var saveRow=g.Save();g.TranslateTransform(0,RowShift(j));
 int w=WidthPer-10,x=(j-StartPedal)*WidthPer+5,sx=98+(j-5)*134;
 Color color=((Bitmap)photo).GetPixel(sx+37,725);
 Color ink=color.GetBrightness()>.55||j==8||j==10||j==11?Color.Black:Color.White;
 var rect=new Rectangle(x,235,w,216);
 using(var paint=new System.Drawing.Drawing2D.LinearGradientBrush(rect,color,color,0f)){
 paint.InterpolationColors=new System.Drawing.Drawing2D.ColorBlend{
 Colors=new[]{ControlPaint.DarkDark(color),ControlPaint.Light(color,.25f),color,color,ControlPaint.Dark(color,.2f),ControlPaint.DarkDark(color)},
 Positions=new float[]{0,.045f,.12f,.88f,.96f,1}};g.FillRectangle(paint,rect);}
 g.FillRectangle(Brushes.Black,x+3,237,w-6,21);
 g.FillEllipse(rig.on[j]?Brushes.Lime:Brushes.DimGray,x+10,243,9,9);
 TextRenderer.DrawText(g,names[j],f,new Rectangle(x+8,239,w-12,19),rig.on[j]?gold:Color.WhiteSmoke,TextFormatFlags.PreserveGraphicsTranslateTransform|TextFormatFlags.HorizontalCenter);
 for(int k=0;k<Count(j);k++){
 var pt=LocationOf(j,k);pt.Y-=RowShift(j);int id=Slot(j,k);
 Dial(g,id,pt.X,pt.Y,ink);
 g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
 using(var brush=new SolidBrush(ink))
 using(var centered=new StringFormat{Alignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap})
 g.DrawString(Title(id),small,brush,new RectangleF(pt.X-36,pt.Y-38,72,17),centered);}
 int cx=x+w/2;g.TranslateTransform(0,-16);
 using(var shade=new SolidBrush(Color.FromArgb(100,0,0,0)))g.FillEllipse(shade,cx-21,421,45,45);
 var saved=g.Save();
 using(var clip=new System.Drawing.Drawing2D.GraphicsPath()){
 clip.AddEllipse(cx-22,416,44,44);g.SetClip(clip);
 g.DrawImage(photo,new Rectangle(cx-32,408,64,60),sx-32+new int[]{1,3,3,2,2,2,3,3,4,5,6}[j-5],872,64,60,GraphicsUnit.Pixel);}
 g.Restore(saved);g.Restore(saveRow);
 }
 int focus=knob>=0?knob:hot;
 if(focus>=0&&focus<96){
 var value=HelpFor(focus).Split('\n')[0];
 g.FillRectangle(Brushes.Black,15,9,276,28);
 TextRenderer.DrawText(g,value,Font,new Rectangle(17,12,272,22),gold,TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPadding);}
 }
 if(face.Height==642)e.Graphics.DrawImageUnscaled(canvas,0,0);
 else {e.Graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;e.Graphics.DrawImage(canvas,face.ClientRectangle);}
 };
 face.MouseDown+=(s,e)=>{
 HoverAt(-1);int id=Hit(e.X,BoardY(e.Y));if(id<0)return;int j=id%16;
 if(ToggleId(id)){var sw=ActiveBar(id);sw.Value=sw.Value>=50?0:100;return;}
 if(id<80&&j>=5&&e.Button==MouseButtons.Right){face.Hide();ActiveBar(id>=32?j:id).Focus();return;}
 if(id>=96){if((ModifierKeys&Keys.Shift)!=0&&Array.IndexOf(ids,j)>=0){Reference(j);return;}power[j].Checked=!power[j].Checked;return;}
 if(e.Button!=MouseButtons.Left)return;knob=id;origin=e.Y;baseValue=ActiveBar(id).Value;face.Capture=true;};
 face.MouseMove+=(s,e)=>{
 if(knob>=0){ActiveBar(knob).Value=Math.Max(0,Math.Min(100,baseValue+origin-e.Y));return;}
 int id=Hit(e.X,BoardY(e.Y));HoverAt(id);face.Cursor=ToggleId(id)?Cursors.Hand:id<0?Cursors.Default:id>=96?Cursors.Hand:Cursors.SizeNS;};
 face.MouseCaptureChanged+=delegate{if(!face.Capture)knob=-1;};
 face.MouseUp+=delegate{knob=-1;face.Capture=false;face.Invalidate();};
 foreach(var c in power)if(c!=null)c.CheckedChanged+=delegate{face.Invalidate();};
 foreach(var c in amount)c.ValueChanged+=delegate{face.Invalidate();};
 FormClosed+=delegate{photo.Dispose();amps.Dispose();if(canvas!=null)canvas.Dispose();};
 }
}
partial class GuitarBox{
 Engine fx=new Engine();
 ComboBox driver=new ComboBox();
 void RunAsio(){
 var asio=new AsioOut(driver.SelectedIndex-1);output=asio;
 if(asio.DriverOutputChannelCount<2)throw new Exception("Choose an ASIO driver with stereo output.");
 if(source.SelectedIndex>0&&source.SelectedIndex!=fileIndex&&source.SelectedIndex!=silentIndex&&source.SelectedIndex!=realDI){
 var fmt=InputFormat(asio.DriverInputChannelCount);var q=new BufferedWaveProvider(fmt){BufferDuration=TimeSpan.FromMilliseconds(150),DiscardOnBufferOverflow=true};rig.input=q;
 float[] floats=new float[65536];byte[] pcm=new byte[131072];
 asio.AudioAvailable+=(s,e)=>{
 e.GetAsInterleavedSamples(floats);
 for(int i=0;i<e.SamplesPerBuffer*fmt.Channels;i++){short v=(short)(Math.Max(-1,Math.Min(1,floats[i]))*32767);pcm[2*i]=(byte)v;pcm[2*i+1]=(byte)(v>>8);}
 q.AddSamples(pcm,0,e.SamplesPerBuffer*fmt.Channels*2);};
 MakeFeed();asio.InitRecordAndPlayback(feed,fmt.Channels,44100);
 }else {MakeFeed();asio.Init(feed);}
 }
}
partial class Engine{
 public volatile int cabinet;
 public volatile double[] ir=new double[]{1};
 double[] memory=new double[2048];int cursor;
 public double Filter(double x){
 if(cabinet==1)return x;
 memory[cursor]=x;double y=0;var h=ir;
 for(int i=0;i<h.Length;i++)y+=memory[(cursor-i)&2047]*h[i];
 cursor=(cursor+1)&2047;return y;
 }
 public void LoadIR(string path){
 var a=Audio.Read(path,2048);double norm=a.Sum(x=>Math.Abs(x));
 if(norm<.00001)throw new Exception("Silent impulse.");
 ir=a.Select(x=>x*2/norm).ToArray();cabinet=2;
 }
 double[] pitch=new double[4096];int head;
 public void Analyze(double x){pitch[head]=x;head=(head+1)&4095;}
 public string Tune(){
 int start=head;var a=new double[1024];double energy=0;
 for(int i=0;i<1024;i++){a[i]=pitch[(start+4*i)&4095];energy+=a[i]*a[i];}
 if(energy<.001)return "Tuner   /   play one note";
 double[] diff=new double[225];double sum=0;
 for(int lag=1;lag<225;lag++){
 for(int i=0;i<768;i++){double d=a[i]-a[i+lag];diff[lag]+=d*d;}
 sum+=diff[lag];diff[lag]=diff[lag]*lag/(sum+1e-15);}
 for(int t=8;t<223;t++)if(diff[t]<.16){
 while(t<223&&diff[t+1]<diff[t])t++;
 double hz=11025/(t+.5*(diff[t-1]-diff[t+1])/(diff[t-1]+diff[t+1]-2*diff[t]+1e-12));
 double note=69+12*Math.Log(hz/440,2);int n=(int)Math.Round(note);
 return "C C# D D# E F F# G G# A A# B".Split(' ')[n%12]+(n/12-1)+"    "+((note-n)*100).ToString("+0;-0;0")+" ct    "+hz.ToString("0.0")+" Hz";}
 return "Tuner   /   sustain note";
 }
 public volatile bool click,drums;
 long frame;public int side;
 public short Mix(double x,int master,int bpm){
 int beat=2646000/bpm;int t=(int)(frame%beat);
 double y=Math.Tanh(x*master*.01);
 if(click&&t<1400)y+=.12*Math.Exp(-t/330.0)*Math.Sin(t*(frame/beat%4==0?.25:.17));
 y+=Tracks(bpm);frame++;
 return (short)(32000*Math.Max(-1,Math.Min(1,y)));
 }

 public Track[] tracks=Enumerable.Range(0,4).Select(i=>new Track()).ToArray();
 public int[] pattern={0x1111,0x1010,0x5555,0x1111};
 public volatile bool loopTracks;
 uint seed=7;
 public double Tracks(int bpm){
 double y=0;
 foreach(var tr in tracks)y+=tr.Sample(frame,loopTracks,side);
 if(drums){
 int step=661500/bpm;int i=(int)(frame/step%16),t=(int)(frame%step);
 seed=seed*1664525+1013904223;double noise=seed/2147483648.0-1;
 if((pattern[0]&(1<<i))!=0)y+=.23*Math.Sin(.008*t+10*(1-Math.Exp(-t/700.0)))*Math.Exp(-t/2800.0);
 if((pattern[1]&(1<<i))!=0)y+=(.14*noise+.065*Math.Sin(.026*t))*Math.Exp(-t/1800.0);
 if((pattern[2]&(1<<i))!=0)y+=.085*noise*Math.Exp(-t/360.0);
 }
 return y;
 }
 public void Reset(){frame=0;head=0;Array.Clear(memory,0,memory.Length);Array.Clear(pitch,0,pitch.Length);ResetNoise();}
}
sealed class Clip{
 public readonly float[] samples;public readonly int channels;
 public int Frames{get{return samples.Length/channels;}}
 public Clip(float[] x,int c){samples=x;channels=c;}}
class Track{
 public volatile Clip clip=new Clip(new float[0],1);
 public float[] audio{get{return clip.samples;}}
 public volatile int gain=60,delay,pan;
 public volatile bool mute;
 public double Sample(long frame,bool loop,int side=0){
 var a=clip;long i=frame-delay*441L;
 if(mute||i<0||a.Frames==0)return 0;
 if(loop)i%=a.Frames;
 return i<a.Frames?a.samples[i*a.channels+(a.channels==2?side:0)]*gain*.01*(1-Math.Max(0,side==0?pan:-pan)*.01):0;
 }
}
static class Audio{
 public static float[] Read(string file,int limit=26460000){return Decode(file,limit,true).samples;}
 public static Clip Decode(string file,int limit=26460000,bool mono=false){
 using(var f=new AudioFileReader(file)){
 if(limit>2048&&f.TotalTime.TotalMinutes>10)throw new Exception("Use a track under 10 minutes.");
 ISampleProvider src=f;
 if(mono&&src.WaveFormat.Channels==2)src=new NAudio.Wave.SampleProviders.StereoToMonoSampleProvider(src);
 int channels=src.WaveFormat.Channels;limit*=channels;if(channels<1||channels>2)throw new Exception("Use mono or stereo audio.");
 if(src.WaveFormat.SampleRate!=44100)src=new NAudio.Wave.SampleProviders.WdlResamplingSampleProvider(src,44100);
 var buf=new float[8192];var list=new List<float>();int n;
 while(list.Count<limit&&(n=src.Read(buf,0,Math.Min(buf.Length,limit-list.Count)))>0)list.AddRange(buf.Take(n));
 if(list.Count==0)throw new Exception("Empty audio");return new Clip(list.ToArray(),channels);
 }}
 public static void Write(string file,float[] data,int channels=1){
 using(var w=new WaveFileWriter(file,new WaveFormat(44100,16,channels)))w.WriteSamples(data,0,data.Length);
 }
}
partial class GuitarBox{
 Surface[] waves=new Surface[4];int[] from=new int[4],to=new int[4];
 void Import(int j,string file){SetClip(j,Audio.Decode(file));}
 void SetClip(int j,Clip a){Commit();fx.tracks[j].clip=a;from[j]=to[j]=0;if(waves[j]!=null&&!waves[j].IsDisposed)waves[j].Invalidate();Commit();}
 void Edit(bool test=false){
 var f=new Form{Text="GuitarBox   /   Tracks and sequence",ClientSize=new Size(1080,655),BackColor=BackColor,ForeColor=Color.White,Font=Font,AutoScroll=true};
 Action<Control> add=c=>f.Controls.Add(c);
 Func<string,int,int,int,Action,Button> btn=(name,x,y,w,act)=>{var b=Put(new Button(),name,x,y,w,28);add(b);b.Click+=delegate{try{act();}catch(Exception ex){MessageBox.Show(ex.Message);}};return b;};
 add(Put(new Label(),"  Drag across a waveform, then keep or cut the selection. Volume, 10 ms offset and pan on the right.",15,8,715,25));
 trackEditor=f;refreshTracks=null;
 btn("Undo",745,5,85,()=>Travel(false));btn("Redo",839,5,85,()=>Travel(true));
 for(int k=0;k<4;k++){
 int j=k,y=40+j*95;Track tr=fx.tracks[j];
 btn("Load "+(j+1),15,y,85,delegate{using(var d=new OpenFileDialog{Filter="Audio|*.wav;*.mp3;*.aiff"})if(d.ShowDialog()==DialogResult.OK)Import(j,d.FileName);});
 var waveView=waves[j]=Put(new Surface(),"",110,y,490,82);add(waveView);
 waveView.Paint+=(s,e)=>{
 var a=tr.audio;var g=e.Graphics;int w=waveView.Width;
 if(a.Length==0){g.DrawString("Empty track",Font,Brushes.Silver,10,30);return;}
 int l=Math.Min(from[j],to[j]),r=Math.Max(from[j],to[j]);
 g.FillRectangle(Brushes.DarkSlateBlue,l,0,r-l,82);
 var clip=tr.clip;int ch=clip.channels;
 for(int c=0;c<ch;c++)for(int i=0;i<w;i++){
 float peak=0;int end=(int)((long)(i+1)*clip.Frames/w);
 for(int n=(int)((long)i*clip.Frames/w);n<end;n+=Math.Max(1,clip.Frames/(w*200)))peak=Math.Max(peak,Math.Abs(a[n*ch+c]));
 int center=(41+82*c)/ch;g.DrawLine(c==0?Pens.Turquoise:Pens.Wheat,i,center-peak*39/ch,i,center+peak*39/ch);}
 g.DrawString((ch==2?"Stereo  L / R   ":"Mono   ")+(clip.Frames/44100.0).ToString("0.00")+" s",Font,Brushes.White,3,1);};
 waveView.MouseDown+=(s,e)=>{from[j]=to[j]=e.X;waveView.Invalidate();};
 waveView.MouseMove+=(s,e)=>{if(e.Button==MouseButtons.Left){to[j]=Math.Max(0,Math.Min(waveView.Width,e.X));waveView.Invalidate();}};
 Action<bool> trim=keep=>{var clip=tr.clip;var a=clip.samples;int l=(int)((long)Math.Min(from[j],to[j])*a.Length/waveView.Width),r=(int)((long)Math.Max(from[j],to[j])*a.Length/waveView.Width);
 l-=l%clip.channels;r-=r%clip.channels;if(r>l)SetClip(j,new Clip(keep?a.Skip(l).Take(r-l).ToArray():a.Take(l).Concat(a.Skip(r)).ToArray(),clip.channels));};
 btn("Keep",610,y,66,()=>trim(true));btn("Cut",681,y,62,()=>trim(false));btn("VST3",748,y,84,()=>Plugin(j));
 btn("Clear",839,y,85,()=>SetClip(j,new Clip(new float[0],1)));
 var mute=Put(new CheckBox(),"Mute",15,y+38,85,30);add(mute);mute.Checked=tr.mute;mute.CheckedChanged+=delegate{tr.mute=mute.Checked;};
 var vol=Put(new TrackBar(),"",610,y+38,186,40);add(vol);vol.Maximum=100;vol.TickFrequency=10;vol.Value=tr.gain;vol.ValueChanged+=delegate{tr.gain=vol.Value;};
 var pan=Put(new TrackBar(),"",931,y+38,135,40);add(pan);pan.Minimum=-100;pan.Maximum=100;pan.TickFrequency=50;pan.Value=tr.pan;
 var position=Put(new Label(),"",935,y,130,27);add(position);
 Action showPan=()=>position.Text=tr.pan==0?"Pan   Center":"Pan   "+(tr.pan<0?"L ":"R ")+Math.Abs(tr.pan)+"%";showPan();
 pan.ValueChanged+=delegate{tr.pan=pan.Value;showPan();};pan.DoubleClick+=delegate{pan.Value=0;};
 refreshTracks+=delegate{pan.Value=tr.pan;};
 var off=Put(new NumericUpDown(),"",808,y+40,110,29);add(off);off.Maximum=60000;off.Value=tr.delay;off.ValueChanged+=delegate{tr.delay=(int)off.Value;};refreshTracks+=delegate{mute.Checked=tr.mute;vol.Value=tr.gain;off.Value=tr.delay;from[j]=to[j]=0;waveView.Invalidate();};
 }
 for(int lane=0;lane<4;lane++){
 int j=lane;add(Put(new Label(),new[]{"Kick","Snare","Hat","FX boost"}[j],15,425+34*j,93,30));
 for(int step=0;step<16;step++){
 int bit=1<<step;var pad=Put(new CheckBox(),(step+1).ToString(),112+step*51,425+j*34,48,31);add(pad);pad.Appearance=Appearance.Button;pad.FlatAppearance.CheckedBackColor=j==3?Color.DarkOrange:Color.Teal;
 pad.Checked=(fx.pattern[j]&bit)!=0;pad.CheckedChanged+=delegate{if(pad.Checked)fx.pattern[j]|=bit;else fx.pattern[j]&=~bit;};refreshTracks+=delegate{pad.Checked=(fx.pattern[j]&bit)!=0;};
 }}
 btn("Play / stop",15,574,120,()=>{if(output==null)Start();else Stop();});
 btn("Export mix",145,574,125,Export);
 var lp=Put(new CheckBox(),"Loop tracks",284,574,124,30);add(lp);lp.Checked=fx.loopTracks;refreshTracks+=delegate{lp.Checked=fx.loopTracks;};lp.CheckedChanged+=delegate{fx.loopTracks=lp.Checked;};
 add(Put(new Label(),"FX boost applies the selected pedal on marked sixteenths.",417,575,511,30));
 add(Put(new Label(),"  Export includes tracks and enabled drums. Record the guitar to a track first. Save your mix before closing GuitarBox.",15,614,920,28));
 if(test){
 f.Opacity=0;f.ShowInTaskbar=false;f.Show();Application.DoEvents();
 using(var bmp=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(bmp,new Rectangle(0,0,f.Width,f.Height));bmp.Save("tracks.png");}
 from[0]=0;to[0]=245;int old=fx.tracks[0].audio.Length;f.Controls.OfType<Button>().First(b=>b.Text=="Keep").PerformClick();
 if(fx.tracks[0].audio.Length!=old/2)throw new Exception("Trim");Travel(false);if(fx.tracks[0].audio.Length!=old)throw new Exception("Undo trim");Travel(true);if(fx.tracks[0].audio.Length!=old/2)throw new Exception("Redo trim");f.Close();
 }else f.ShowDialog(this);refreshTracks=null;trackEditor=null;f.Dispose();
 }
 void Export(){
 using(var d=new SaveFileDialog{Filter="Wave mix|*.wav"}){
 if(d.ShowDialog()!=DialogResult.OK)return;
 WriteMix(d.FileName);}}
 void WriteMix(string path){
 Engine export=new Engine{tracks=fx.tracks,drums=fx.drums,pattern=fx.pattern,loopTracks=fx.loopTracks};
 int length=fx.tracks.Max(t=>t.audio.Length==0?0:t.clip.Frames+t.delay*441);
 if(length==0)length=16*(661500/rig.bpm);
 int channels=fx.tracks.Any(t=>(t.clip.channels==2||t.pan!=0)&&t.clip.Frames>0)?2:1;
 var right=new Engine{side=1,tracks=fx.tracks,drums=fx.drums,pattern=fx.pattern,loopTracks=fx.loopTracks};
 using(var w=new WaveFileWriter(path,new WaveFormat(44100,16,channels))){
 float[] a=new float[8192];for(int i=0;i<length;i+=4096){int n=Math.Min(4096,length-i);for(int k=0;k<n;k++){
 a[k*channels]=export.Mix(0,0,rig.bpm)/32768f;if(channels==2)a[k*2+1]=right.Mix(0,0,rig.bpm)/32768f;}w.WriteSamples(a,0,n*channels);}
 }}
}
partial class GuitarBox{
 NAudio.Midi.MidiIn midi;
 ComboBox bank3,recordTrack;
 void MidiMessage(int code,int value){
 if(code>=20&&code<=30&&value>=64)power[code-15].Checked=!power[code-15].Checked;
 if(code==7)amount[4].Value=value*100/127;
 if(code==64&&value>=64)play.PerformClick();
 if(code==65&&value>=64)rec.PerformClick();
 }
 void Listen(int id){
 if(midi!=null){midi.Dispose();midi=null;}
 if(id<0)return;
 try{
 midi=new NAudio.Midi.MidiIn(id);
 midi.MessageReceived+=(s,e)=>{
 int msg=e.RawMessage;int cmd=msg&240,num=(msg>>8)&127,v=(msg>>16)&127;
 if(!IsDisposed&&IsHandleCreated)BeginInvoke((Action)delegate{
 if(cmd==176)MidiMessage(num,v);
 if(cmd==192&&num<5){bank3.SelectedIndex=num;Factory(num);}
 });};
 midi.Start();
 }catch(Exception ex){MessageBox.Show(ex.Message);}
 }
 void Plugin(int j){
 if(fx.tracks[j].audio.Length==0)throw new Exception("Load a track first.");
 using(var d=new OpenFileDialog{Filter="Trusted Windows VST3 module|*.vst3",InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles)+@"\VST3"}){
 if(d.ShowDialog()!=DialogResult.OK)return;
 string path=d.FileName;
 var parent=Directory.GetParent(path);
 while(parent!=null){if(parent.Name.EndsWith(".vst3",StringComparison.OrdinalIgnoreCase)){path=parent.FullName;break;}parent=parent.Parent;}
 string dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());Directory.CreateDirectory(dir);
 string a=Path.Combine(dir,"in.wav"),b=Path.Combine(dir,"out.wav");
 try{
 var clip=fx.tracks[j].clip;Audio.Write(a,clip.samples,clip.channels);
 var python=Path.Combine(Root,@"host\Scripts\python.exe");if(!File.Exists(python))python=Path.Combine(Root,@"host\python.exe");if(!File.Exists(python))throw new Exception("Set up the optional VST3 host first. See README.md.");var info=new System.Diagnostics.ProcessStartInfo(python,"render.py \""+path+"\" \""+a+"\" \""+b+"\""){WorkingDirectory=Root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
 using(var proc=System.Diagnostics.Process.Start(info)){
 string error=proc.StandardError.ReadToEnd();proc.WaitForExit();if(proc.ExitCode!=0)throw new Exception("Plugin failed. Original clip retained. "+error);}
 Import(j,b);
 }finally{File.Delete(a);File.Delete(b);Directory.Delete(dir);}
 }}
}
partial class Engine{
 public volatile int mains,autoPedal=-1;
 public volatile bool suppress;
 double[] x1=new double[3],x2=new double[3],y1=new double[3],y2=new double[3];
 double[] coeff=new double[3];int active;
 double rms;
 void ResetNoise(){active=0;rms=0;}
 public double Reduce(double x){
 int hz=mains;
 if(hz!=active){active=hz;for(int i=0;i<3;i++){coeff[i]=2*Math.Cos(2*Math.PI*hz*(i+1)/44100);x1[i]=x2[i]=y1[i]=y2[i]=0;}}
 if(hz!=0)for(int i=0;i<3;i++){
 const double r=.99935;
 double y=x-coeff[i]*x1[i]+x2[i]+r*coeff[i]*y1[i]-r*r*y2[i];
 x2[i]=x1[i];x1[i]=x;y2[i]=y1[i];y1[i]=y;x=y;}
 rms+=.001*(x*x-rms);
 return suppress?x*rms/(rms+.000008):x;
 }
 public bool Boost(int j,int bpm){return autoPedal==j&&(pattern[3]&(1<<((int)(frame/(661500/bpm)%16))))!=0;}
}
partial class GuitarBox{
 CabWindow studio; ComboBox cabMenu;
 void UseStudio(){cabMenu.SelectedIndex=fx.cabinet=7;}
 void Tools(){
 bank3=Controls.OfType<ComboBox>().First(c=>c.Items.Contains("Ambient drift"));
 Func<string,int,Label> label=(name,y)=>{var c=Put(new Label(),name,938,y,222,25);c.ForeColor=gold;c.BackColor=BackColor;return c;};
 Func<string,int,Button> btn=(name,y)=>Put(new Button(),name,938,y,222,32);
 Func<string[],int,ComboBox> combo=(items,y)=>{var c=Put(new ComboBox(),"",938,y,222,28);c.Items.AddRange(items);c.SelectedIndex=0;return c;};
 btn("Amp view  /  Routing",15).Click+=delegate{face.Visible=!face.Visible;};
 btn("Tracks  +  sequencer",53).Click+=delegate{Edit(false);};
 label("AUDIO ENGINE",98);
 Put(driver,"",938,123,222,28);driver.Items.Add("Windows Wave");
 try{driver.Items.AddRange(AsioOut.GetDriverNames());}catch{}
 driver.SelectedIndex=0;
 driver.SelectedIndexChanged+=delegate{dest.Enabled=driver.SelectedIndex==0;status.Text=driver.SelectedIndex==0?"Windows audio":"ASIO follows the first input and output pairs.";};
 var openCab=btn("Boxes && speakers   /   Edit",149);openCab.ForeColor=gold;
 var cabinet=combo(new[]{"Stock cabinet","Cabinet off","Load impulse WAV...","Auto IR by amp","IR / Eminence","IR / Celestion","IR / Mesa","Boxes & speakers"},184);
 cabMenu=cabinet;UseStudio();
 openCab.Click+=delegate{UseStudio();if(studio==null||studio.IsDisposed){studio=new CabWindow(fx.desk,UseStudio);studio.Show(this);}else studio.Activate();};
 tips.SetToolTip(cabinet,"Boxes & speakers uses the six-cabinet editor. Auto IR uses Eminence for Glass, Celestion for Crunch and Mesa for High Gain.\nChoose Cabinet off to send to another speaker simulator.");
 cabinet.SelectionChangeCommitted+=delegate{
 if(cabinet.SelectedIndex==2){
 using(var d=new OpenFileDialog{Filter="Cabinet impulse|*.wav"})try{
 if(d.ShowDialog()==DialogResult.OK){fx.LoadIR(d.FileName);status.Text=Path.GetFileName(d.FileName);}
 }catch(Exception ex){MessageBox.Show(ex.Message);}cabinet.SelectedIndex=fx.cabinet;
 }else fx.cabinet=cabinet.SelectedIndex;};
 var tuner=label("Tuner   /   press Play",226);
 var timer=new Timer{Interval=180};timer.Tick+=delegate{if(output!=null)tuner.Text=fx.Tune();};timer.Start();
 var met=Put(new CheckBox(),"Click",938,257,100,31);met.CheckedChanged+=delegate{fx.click=met.Checked;};
 var drum=Put(new CheckBox(),"Drums",1045,257,115,31);drum.CheckedChanged+=delegate{fx.drums=drum.Checked;};
 label("RECORD DESTINATION",303);
 recordTrack=combo(new[]{"File only","File + track 1","File + track 2","File + track 3","File + track 4"},329);
 label("MIDI FOOT CONTROL",366);
 var port=combo(new[]{"MIDI off"},390);
 for(int j=0;j<NAudio.Midi.MidiIn.NumberOfDevices;j++)port.Items.Add(NAudio.Midi.MidiIn.DeviceInfo(j).ProductName);
 port.SelectedIndexChanged+=delegate{Listen(port.SelectedIndex-1);};
 FormClosed+=delegate{timer.Dispose();Listen(-1);};
 label("NOISE CONTROL",430);
 var hum=combo(new[]{"Hum filter off","50 Hz + harmonics","60 Hz + harmonics"},455);
 hum.SelectedIndexChanged+=delegate{fx.mains=hum.SelectedIndex==0?0:hum.SelectedIndex==1?50:60;};
 var quiet=Put(new CheckBox(),"Low-level expander",938,489,222,30);
 quiet.CheckedChanged+=delegate{fx.suppress=quiet.Checked;};
 label("16-STEP AUTOMATION",533);
 var auto=combo(new[]{"FX boost off"}.Concat(names.Skip(5)).ToArray(),558);
 auto.SelectedIndexChanged+=delegate{fx.autoPedal=auto.SelectedIndex==0?-1:auto.SelectedIndex+4;};
 label("AMP CALIBRATION",597);
 var calibration=combo(new[]{"Circuit only","Deluxe / JCM / 5153","Deluxe / JVM / HT-1"},622);
 calibration.SelectedIndex=1;rig.profile=1;
 calibration.SelectedIndexChanged+=delegate{rig.profile=calibration.SelectedIndex;};
 tips.SetToolTip(calibration,"In amp order: clean, crunch, high gain. The first set uses NAM references.\nThe second substitutes recorded Marshall JVM and Blackstar HT-1 responses.");
 var fuzz=Put(new CheckBox(),"Big Muff calibration",938,732,222,26);fuzz.Checked=rig.matchFuzz=true;
 fuzz.CheckedChanged+=delegate{rig.matchFuzz=fuzz.Checked;};
 var pedals=combo(new[]{"Pedals / v0.7","Pedals / 7 matched","Pedals / 7 + 3 modeled"},765);pedals.SelectedIndex=2;
 pedals.SelectedIndexChanged+=delegate{rig.pedalMode=pedals.SelectedIndex;face.Invalidate();};
 tips.SetToolTip(pedals,"7 matched uses recorded responses. The full mode also updates Gate, Octave Fuzz and Crusher.\nBig Muff is controlled separately.");
 tracked=new Control[]{bank3,met,drum,hum,quiet,auto,calibration,fuzz,pedals};tips.SetToolTip(fuzz,"Corrects the Fuzz pedal using paired recordings. Turn on Fuzz to hear it.");
 }
}
partial class Engine { public readonly Desk desk=new Desk(); }
sealed class Desk {
 public static readonly float[] data=Read();
 static float[] Read(){
 byte[] b=File.ReadAllBytes(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Profiles","drivers.bin"));
 if(b.Length!=34*4096)throw new InvalidDataException("Cabinet bank");
 float[] x=new float[34*1024];Buffer.BlockCopy(b,0,x,0,b.Length);return x;}
 public int choice=6,model;
 public int id{get{return choice==6?(model==0?0:model+2):choice;}}
 public static int[] Default(){return new[]{0,0,50,0};}
 public int[][] bank=Enumerable.Range(0,6).Select(i=>Default()).ToArray();
 public int[] p{get{return bank[id];}}
 public volatile Kernel active;
 public Desk(){Update();}
 public void Update(){active=new Kernel(id,p);}
 public IEnumerable<int> Save(){return new[]{choice}.Concat(bank.SelectMany(x=>x));}
 public void Load(int[] a){
 int stride=(a.Length-1)/6;
 if((stride!=4&&stride!=3&&stride!=12&&stride!=16)||a[0]>6)throw new InvalidDataException("Cabinet settings");
 if(stride==4)for(int i=0;i<6;i++)if(a[4+i*4]>(i==1?3:5))throw new InvalidDataException("Speaker size");
 choice=a[0];for(int i=0;i<6;i++){bank[i][3]=0;Array.Copy(a,1+i*stride+(stride<=4?0:9),bank[i],0,stride==4?4:3);}Update();}
 public sealed class Kernel {
 public readonly double[] h=new double[1024];public double hp,lp;
 public Kernel other;public Kernel(int c,int[] a,bool first=true){if(first)other=new Kernel(c,a,false);
 double gain=Math.Pow(10,(a[2]-50)*.012);
 hp=a[0]==0?0:1-Math.Exp(-2*Math.PI*(30+2*a[0])/44100);
 double t=Math.Tan(Math.PI*(16000-140*a[1])/44100);lp=a[1]==0?1:t/(1+t);
 for(int i=0;i<1024;i++)h[i]=gain*data[(c*6-(c>1?2:0)+a[3])*1024+i];}
 double low,high,prior;
 public double Tick(double[] x,int pos){
 double y=0;for(int i=0;i<h.Length;i++)y+=h[i]*x[(pos-i)&2047];
 low+=hp*(y-low);double z=y-low;if(lp==1)return z;high=lp*(z+prior)+(1-2*lp)*high;prior=z;return high;}
 }
 public sealed class Voice{
 readonly double[] x=new double[2048];int pos,left;Kernel now,old;
 public double Run(double y,Kernel next){
 if(now!=next&&left==0){old=now;now=next;if(old!=null)left=256;}
 pos=(pos+1)&2047;x[pos]=y;
 double v=now.Tick(x,pos);if(left>0)v+=(old.Tick(x,pos)-v)*left--/256.0;return v;}
 }
}
sealed class CabDial:Control {
 public int n,initial;public Action<int> change;public Func<int,string> format;
 int origin;double start;
 public CabDial(){DoubleBuffered=true;Cursor=Cursors.SizeNS;TabStop=true;}
 void MoveTo(double v){n=Math.Min(100,Math.Max(0,(int)Math.Round(v)));change(n);Invalidate();}
 protected override void OnMouseDown(MouseEventArgs e){Focus();Capture=true;origin=Cursor.Position.Y;start=n;}
 protected override void OnMouseMove(MouseEventArgs e){if(Capture&&e.Button==MouseButtons.Left){int y=Cursor.Position.Y;start=Math.Max(0,Math.Min(100,start+(origin-y)*(ModifierKeys==Keys.Shift?.15:.8)));origin=y;MoveTo(start);}}
 protected override void OnMouseUp(MouseEventArgs e){Capture=false;}
 protected override void OnMouseWheel(MouseEventArgs e){MoveTo(n+Math.Sign(e.Delta)*(ModifierKeys==Keys.Shift?1:5));}
 protected override void OnDoubleClick(EventArgs e){MoveTo(initial);start=initial;}
 protected override void OnPaint(PaintEventArgs e){
 var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
 int x=Width/2;var r=new Rectangle(x-25,28,50,50);
 using(var b=new System.Drawing.Drawing2D.LinearGradientBrush(r,Color.FromArgb(111,114,115),Color.FromArgb(19,20,21),85f))
 using(var p=new Pen(ForeColor,3)){
 g.DrawArc(Pens.Gray,x-30,23,60,60,135,270);g.DrawArc(p,x-30,23,60,60,135,2.7f*n);
 g.FillEllipse(b,r);g.DrawEllipse(Pens.Black,r);g.FillEllipse(Brushes.Black,x-20,33,40,40);
 double t=(135+2.7*n)*Math.PI/180;g.DrawLine(p,x+(float)Math.Cos(t)*9,53+(float)Math.Sin(t)*9,x+(float)Math.Cos(t)*22,53+(float)Math.Sin(t)*22);}
 TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,Width,21),Color.WhiteSmoke,TextFormatFlags.HorizontalCenter);
 TextRenderer.DrawText(g,format(n),Font,new Rectangle(0,84,Width,24),ForeColor,TextFormatFlags.HorizontalCenter);}
}
sealed class CabWindow:Form {
 readonly string[] names={"Tweed  1×12","Blackface  4×10","Damien  2×12","1960  4×12","Oversize  4×12","Tangerine  4×12"};
 readonly string[] refs={"Fender Deluxe   /   12″ combo","Fender Super Reverb   /   four 10″ speakers","Marshall 1936   /   closed back","Marshall 1960   /   angled stack","Mesa Standard   /   oversized enclosure","Orange   /   straight enclosure"};
 readonly string[] twelve={"Original cabinet","Celestion Vintage 30   ·   60 W","Celestion G12M Greenback   ·   25 W","Celestion G12H-75 Creamback   ·   75 W","Celestion G12T-75   ·   75 W","Celestion Blue   ·   15 W"};
 readonly string[] ten={"Original cabinet","Celestion G10 Greenback   ·   30 W","Celestion G10 Gold   ·   40 W","Celestion Ten 30   ·   30 W"};
 readonly string[] notes={"Unchanged cabinet recording","Warm lows and prominent mids","Punchy mids with a softer top","Firm bass and a sharp attack","Strong lows and a recessed middle","Bright chime and warm lows","Full mids and a rounded top","Warm, open and bright","Warm lows with clear upper mids"};
 ComboBox speaker;bool syncing;
 public void TestSpeakers(){
 for(int i=0;i<6;i++){tabs[i].PerformClick();for(int j=0;j<speaker.Items.Count;j++){speaker.SelectedIndex=j;if(d.p[3]!=j||d.id!=i)throw new Exception("Speaker switch");}speaker.SelectedIndex=0;}
 tabs[3].PerformClick();speaker.SelectedIndex=2;}
 Desk d;Action enable;ToolTip tips=new ToolTip{InitialDelay=440,AutoPopDelay=16000};
 Image sheet=Image.FromFile(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"cabs.png"));
 Color gold=Color.FromArgb(243,191,111),mint=Color.FromArgb(104,217,192),panel=Color.FromArgb(38,41,45);
 Button[] tabs=new Button[6];CabDial[] knobs=new CabDial[3];Button auto;
 T Add<T>(T c,string s,int x,int y,int w,int h,string hint) where T:Control{
 c.SetBounds(x,y,w,h);c.Text=s;c.ForeColor=ForeColor;c.BackColor=panel;Controls.Add(c);
 if(hint!="")tips.SetToolTip(c,hint);
 var b=c as Button;if(b!=null){b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;b.Cursor=Cursors.Hand;}
 return c;}
 void DrawCab(Graphics g,int i,Rectangle box){
 var src=new Rectangle(i%3*512,i<3?0:460,512,i<3?460:564);
 double scale=Math.Min(box.Width/512.0,box.Height/(double)src.Height);
 int w=(int)(512*scale),h=(int)(src.Height*scale);
 g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
 g.DrawImage(sheet,new Rectangle(box.X+(box.Width-w)/2,box.Y+(box.Height-h)/2,w,h),src,GraphicsUnit.Pixel);}
 void Edit(){enable();d.Update();}
 void Dial(int i,string label,int x,int y,Func<int,string> f,string tip){
 var k=knobs[i]=Add(new CabDial(),label,x,y,101,111,tip+"\nDrag vertically or scroll. Shift for fine steps. Double-click to reset.");
 k.initial=Desk.Default()[i];k.format=f;k.ForeColor=i>=3&&i<=5?mint:gold;
 k.change=v=>{d.p[i]=v;Edit();};}
 public CabWindow(Desk desk,Action activate){
 d=desk;enable=activate;Text="GuitarBox    /    Boxes & speakers";DoubleBuffered=true;
 ClientSize=new Size(990,568);Font=new Font("Segoe UI",9.5f,FontStyle.Bold);FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
 BackColor=Color.FromArgb(19,21,24);ForeColor=Color.WhiteSmoke;
 for(int i=0;i<6;i++){int j=i;
 var b=tabs[i]=Add(new Button{TextAlign=ContentAlignment.BottomCenter},names[i],15+161*i,15,155,123,refs[i]+"\nSelect and keep this cabinet when changing amps.");
 b.Paint+=(s,e)=>DrawCab(e.Graphics,j,new Rectangle(3,3,149,90));b.Click+=delegate{d.choice=j;Edit();RefreshDesk();};}
 auto=Add(new Button(),"Follow amp",476,466,172,36,"Glass selects Tweed, Crunch selects 1960 and High Gain selects Oversize.");
 auto.Click+=delegate{d.choice=6;Edit();RefreshDesk();};
 Add(new Button(),"Reset this cabinet",662,466,190,36,"Restore the speaker, tone and output controls for this cabinet.").Click+=delegate{d.bank[d.id]=Desk.Default();Edit();RefreshDesk();};
 speaker=Add(new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat},"",476,254,376,29,"Fit one matching speaker model to all slots. Wattage is per speaker. Original restores the unmodified recording.");
 speaker.SelectedIndexChanged+=delegate{if(syncing||speaker.SelectedIndex<0)return;d.p[3]=speaker.SelectedIndex;Edit();Invalidate();};
 Dial(0,"Low cut",476,336,v=>v==0?"Off":(30+2*v)+" Hz","Remove low-frequency rumble from this speaker.");
 Dial(1,"High cut",610,336,v=>v==0?"Off":(16-.14*v).ToString("0.0")+" kHz","Roll off high-frequency fizz. Clockwise reduces the cutoff.");
 Dial(2,"Output",744,336,v=>((v-50)*.24).ToString("0.0")+" dB","Adjust level for this cabinet. Reduce if peaks clip.");
 Add(new Label{TextAlign=ContentAlignment.MiddleCenter},"Drag or scroll   •   Shift for fine control   •   Double-click to reset",403,518,540,30,"");
 RefreshDesk();}
 public void RefreshDesk(){
 syncing=true;speaker.BeginUpdate();speaker.Items.Clear();speaker.Items.AddRange(d.id==1?ten:twelve);speaker.SelectedIndex=d.p[3];speaker.EndUpdate();syncing=false;
 for(int i=0;i<6;i++){tabs[i].BackColor=i==d.id?gold:panel;tabs[i].ForeColor=i==d.id?Color.Black:ForeColor;}
 auto.ForeColor=d.choice==6?mint:ForeColor;for(int i=0;i<3;i++){knobs[i].n=d.p[i];knobs[i].Invalidate();}Invalidate();}
 protected override void OnPaint(PaintEventArgs e){
 var g=e.Graphics;DrawCab(g,d.id,new Rectangle(16,171,390,363));
 using(var f=new Font("Segoe UI",15,FontStyle.Bold))g.DrawString(names[d.id],f,Brushes.Wheat,476,158);
 g.DrawString(refs[d.id],Font,Brushes.WhiteSmoke,476,196);
 g.DrawString("SPEAKERS     /     "+new[]{"1 × 12″","4 × 10″","2 × 12″","4 × 12″","4 × 12″","4 × 12″"}[d.id],Font,Brushes.Wheat,476,226);
 g.DrawString(notes[d.p[3]+(d.id==1&&d.p[3]>0?5:0)],Font,Brushes.Silver,476,291);}
 protected override void Dispose(bool b){if(b){sheet.Dispose();tips.Dispose();}base.Dispose(b);}
}

partial class Rig {
 internal bool supplied,paired;
 internal byte[] Take{get{return clean;}}
}
sealed class Pair:IWaveProvider{
 public WaveFormat WaveFormat{get;private set;}
 public readonly int channels;
 int leftPeak,rightPeak;
 public int Drain(int side){return side==0?System.Threading.Interlocked.Exchange(ref leftPeak,0):System.Threading.Interlocked.Exchange(ref rightPeak,0);}
 Rig l,r;IWaveProvider src;int pick;
 byte[] raw=new byte[0],a=new byte[0],b=new byte[0],rec=new byte[0];
 public Pair(Rig main,int mode=0){
 l=main;r=new Rig();r.fx.side=1;l.paired=r.paired=true;
 src=l.input;l.input=null;l.supplied=r.supplied=src!=null;
 pick=src!=null&&src.WaveFormat.Channels==2?mode:0;
 channels=pick==0&&src!=null?src.WaveFormat.Channels:1;
 WaveFormat=new WaveFormat(44100,16,2);}
 public int Read(byte[] dst,int offset,int count){
 int n=count/4,m=n*2;
 if(raw.Length<count){raw=new byte[count];a=new byte[m];b=new byte[m];rec=new byte[count];}
 if(src!=null){
 int stride=src.WaveFormat.BlockAlign,need=n*stride;
 int got=src.Read(raw,0,need);if(got<need)Array.Clear(raw,got,need-got);
 for(int i=0;i<n;i++){int j=i*stride+(pick==2?2:0),k=j+(channels==2?2:0);
 a[i*2]=raw[j];a[i*2+1]=raw[j+1];b[i*2]=raw[k];b[i*2+1]=raw[k+1];}}
 r.model=l.model;r.extra=l.extra;r.on=l.on;r.mix=l.mix;r.v=l.v;r.order=l.order;r.profile=l.profile;r.matchFuzz=l.matchFuzz;r.trimDb=l.trimDb;r.bpm=l.bpm;r.bypass=l.bypass;r.pedalMode=l.pedalMode;r.dry=l.dry;
 var x=l.fx;var y=r.fx;y.cabinet=x.cabinet;y.ir=x.ir;y.tracks=x.tracks;y.pattern=x.pattern;y.loopTracks=x.loopTracks;y.mains=x.mains;y.suppress=x.suppress;y.drums=x.drums;y.click=x.click;y.autoPedal=x.autoPedal;
 var kernel=x.desk.active;l.blockKernel=kernel;r.blockKernel=kernel.other;
 l.Read(a,0,m);r.Read(b,0,m);leftPeak=Math.Max(leftPeak,l.inPeak);rightPeak=Math.Max(rightPeak,r.inPeak);l.peak=Math.Max(l.peak,r.peak);l.inPeak=Math.Max(l.inPeak,r.inPeak);
 for(int i=0;i<m;i+=2){int j=offset+i*2;dst[j]=a[i];dst[j+1]=a[i+1];dst[j+2]=b[i];dst[j+3]=b[i+1];}
 lock(l.sync)if(l.writer!=null){
 if(channels==1)l.writer.Write(l.Take,0,m);
 else{for(int i=0;i<m;i+=2){int j=i*2;rec[j]=l.Take[i];rec[j+1]=l.Take[i+1];rec[j+2]=r.Take[i];rec[j+3]=r.Take[i+1];}l.writer.Write(rec,0,count);}
 l.frames+=n;}
 return count;}
}
partial class GuitarBox{
 Pair feed;ComboBox inputMode=new ComboBox();
 WaveFormat InputFormat(int max){return new WaveFormat(44100,16,max>=2?2:1);}
 void MakeFeed(){if(inputMode.SelectedIndex==2&&(rig.input==null||rig.input.WaveFormat.Channels!=2))throw new Exception("This source has no right channel. Choose Auto or Mono / left input.");feed=new Pair(rig,inputMode.SelectedIndex==1?1:inputMode.SelectedIndex==2?2:0);}
}

partial class GuitarBox{
 Action refreshTracks;Form trackEditor;
 class State{
 public string rig,signature;public int[] values,gain,delay,pan,pattern;public bool[] mute;public Clip[] clips;public bool loop;public double[] ir;public int cab;
 public bool Same(State b){return b!=null&&signature==b.signature&&ir==b.ir&&clips.SequenceEqual(b.clips);}}
 List<State> edits=new List<State>();int cursorEdit=-1;bool applying,ready;
 Control[] tracked;Button undoButton,redoButton;
 int ValueOf(Control c){if(c is CheckBox)return ((CheckBox)c).Checked?1:0;if(c is ComboBox)return ((ComboBox)c).SelectedIndex;return (int)((NumericUpDown)c).Value;}
 State CaptureState(){
 var t=fx.tracks;var s=new State{rig=Snapshot(true),cab=fx.cabinet,ir=fx.ir,values=tracked.Select(ValueOf).ToArray(),pan=t.Select(v=>v.pan).ToArray(),gain=t.Select(v=>v.gain).ToArray(),delay=t.Select(v=>v.delay).ToArray(),mute=t.Select(v=>v.mute).ToArray(),clips=t.Select(v=>v.clip).ToArray(),loop=fx.loopTracks,pattern=fx.pattern.ToArray()};
 s.signature=s.rig+"|"+s.cab+"|"+String.Join(",",s.values.Concat(s.gain).Concat(s.delay).Concat(s.pan).Concat(s.pattern))+"|"+String.Join(",",s.mute)+s.loop;return s;}
 void UpdateButtons(){undoButton.Enabled=cursorEdit>0;redoButton.Enabled=cursorEdit<edits.Count-1;}
 void Commit(){
 if(!ready||applying||IsDisposed)return;
 var s=CaptureState();if(cursorEdit>=0&&s.Same(edits[cursorEdit]))return;
 edits.RemoveRange(cursorEdit+1,edits.Count-cursorEdit-1);edits.Add(s);
 while(edits.Count>2&&(edits.Count>65||edits.SelectMany(e=>e.clips).Distinct().Sum(c=>(long)c.samples.Length)>134217728L))edits.RemoveAt(0);
 cursorEdit=edits.Count-1;UpdateButtons();}
 void Travel(bool redo){
 Commit();int next=cursorEdit+(redo?1:-1);if(next<0||next>=edits.Count)return;
 applying=true;try{
 State s=edits[next];Restore(s.rig);fx.ir=s.ir;cabMenu.SelectedIndex=fx.cabinet=s.cab;
 for(int j=0;j<tracked.Length;j++){Control c=tracked[j];int n=s.values[j];if(c is CheckBox)((CheckBox)c).Checked=n!=0;else if(c is ComboBox)((ComboBox)c).SelectedIndex=n;else ((NumericUpDown)c).Value=n;}
 for(int j=0;j<4;j++){var t=fx.tracks[j];t.clip=s.clips[j];t.gain=s.gain[j];t.delay=s.delay[j];t.pan=s.pan[j];t.mute=s.mute[j];}
 fx.loopTracks=s.loop;fx.pattern=s.pattern.ToArray();if(refreshTracks!=null)refreshTracks();
 face.Invalidate();cursorEdit=next;edits[next]=CaptureState();UpdateButtons();
 }finally{applying=false;}}
 void History(){
 undoButton=Put(new Button(),"Undo",24,796,80,30);redoButton=Put(new Button(),"Redo",109,796,80,30);
 undoButton.Click+=delegate{Travel(false);};redoButton.Click+=delegate{Travel(true);};
 tips.SetToolTip(undoButton,"Undo  Ctrl+Z");tips.SetToolTip(redoButton,"Redo  Ctrl+Y or Ctrl+Shift+Z");
 Put(inputMode,"",938,797,222,28);inputMode.Items.AddRange(new[]{"Auto / mono or stereo","Mono / left input","Mono / right input"});inputMode.SelectedIndex=0;
 tips.SetToolTip(inputMode,"Auto follows the file or driver channel count. Choose a single input for one guitar on a two-channel interface.");
 ready=true;Commit();
 var timer=new Timer{Interval=160};timer.Tick+=delegate{if(Control.MouseButtons==MouseButtons.None)Commit();};timer.Start();FormClosed+=delegate{timer.Dispose();};}
 bool HistoryKey(Message msg){
 if(!ready||applying||!(ActiveForm==this||ActiveForm!=null&&(ActiveForm==trackEditor||ActiveForm==studio)))return false;
 if(msg.Msg==0x201||msg.Msg==0x204)Commit();
 if(msg.Msg==0x100&&(ModifierKeys&Keys.Control)!=0){
 Keys k=(Keys)msg.WParam.ToInt32();if(k==Keys.Z||k==Keys.Y){Travel(k==Keys.Y||(ModifierKeys&Keys.Shift)!=0);return true;}}
 return false;}
}
partial class GuitarBox{
 void Test13(){
 var left=new float[8192];left[68]=.5f;left[321]=-.25f;left[4080]=.375f;
 Audio.Write("channels.wav",left,2);
 var s=Audio.Decode("channels.wav");
 if(s.channels!=2||s.Frames!=4096||s.samples[68]<.49||s.samples[321]>-.24)throw new Exception("Decode stereo");
 var guitar=new Rig{input=new Loop("channels.wav"),dry=true};guitar.fx.cabinet=7;guitar.on[5]=false;
 var pair=new Pair(guitar);var b=new byte[16384];
 using(guitar.writer=new WaveFileWriter("dry-pair.wav",pair.WaveFormat))pair.Read(b,0,b.Length);
 guitar.writer=null;
 if(!Audio.Decode("dry-pair.wav").samples.SequenceEqual(s.samples))throw new Exception("Record stereo");
 for(int k=0;k<2;k++){
 float[] single=Enumerable.Range(0,4096).Select(i=>left[2*i+k]).ToArray();Audio.Write("one.wav",single);
 var mono=new Rig{input=new Loop("one.wav")};mono.fx.cabinet=7;mono.on[5]=false;
 byte[] z=new byte[8192];mono.Read(z,0,z.Length);
 if(!z.Any(v=>v!=0))throw new Exception("Test signal");
 for(int i=0;i<4096;i++)if(BitConverter.ToInt16(b,4*i+2*k)!=BitConverter.ToInt16(z,2*i))throw new Exception("Channel separation "+k);
 var p=new Pair(new Rig{input=new Loop("channels.wav"),bypass=true},k+1);
 byte[] tmp=new byte[16384];p.Read(tmp,0,tmp.Length);
 if(p.channels!=1||!tmp.Any(v=>v!=0))throw new Exception("Override");
 for(int i=0;i<4096;i++)if(BitConverter.ToInt16(tmp,4*i)!=BitConverter.ToInt16(tmp,4*i+2))throw new Exception("Center mono");
 }
var wet=new Rig{input=new Loop("channels.wav")};wet.on[5]=false;var wp=new Pair(wet);
 using(wet.writer=new WaveFileWriter("wet-stereo.wav",wp.WaveFormat))wp.Read(b,0,b.Length);
 wet.writer=null;var wetData=Audio.Decode("wet-stereo.wav");if(wetData.channels!=2||wetData.Frames!=4096||wp.Drain(0)!=s.samples[68]*32768||wp.Drain(1)!=-s.samples[321]*32768)throw new Exception("Processed stereo meters");
 for(int i=0;i<8192;i++)if(Math.Abs(wetData.samples[i]*32768-BitConverter.ToInt16(b,i*2))>.01)throw new Exception("Processed stereo record");
 using(var w=new WaveFileWriter("input48.wav",new WaveFormat(48000,16,2)))w.WriteSamples(left,0,left.Length);
 var converted=Audio.Decode("input48.wav");if(converted.channels!=2||Math.Abs(converted.Frames-3763)>10)throw new Exception("Rate conversion");
 Import(0,"channels.wav");WriteMix("mix2.wav");var m=Audio.Decode("mix2.wav");if(m.channels!=2||m.samples[68]<.28||m.samples[321]>-.14||m.samples[69]!=0)throw new Exception("Stereo export");
 Edit(true);Travel(false);if(fx.tracks[0].clip.Frames!=4096)throw new Exception("Undo stereo");
 Import(0,"one.wav");WriteMix("mix1.wav");if(Audio.Decode("mix1.wav").channels!=1)throw new Exception("Mono export");
 fx.tracks[0].pan=-100;WriteMix("pan.wav");var pan=Audio.Decode("pan.wav");if(pan.channels!=2||pan.samples[320]==0||pan.samples[321]!=0)throw new Exception("Pan");
 Commit();int old=amount[1].Value;amount[1].Value=old==11?12:11;Commit();Travel(false);if(amount[1].Value!=old)throw new Exception("Undo knob");Travel(true);if(amount[1].Value==old)throw new Exception("Redo knob");
 Travel(false);fx.pattern[0]^=1;int pattern=fx.pattern[0];Commit();if(redoButton.Enabled)throw new Exception("Branch");Travel(false);if(fx.pattern[0]==pattern)throw new Exception("Undo pattern");Travel(true);if(fx.pattern[0]!=pattern)throw new Exception("Redo pattern");
 var before=Snapshot(true);Factory(3);Commit();Travel(false);if(Snapshot(true)!=before)throw new Exception("Undo factory");
 File.WriteAllText("test13.txt","Stereo separation, 48 kHz import, wet and dry recording, L/R meters, mono overrides, mix exports, pan, trims, undo, redo, branch and factory passed.");
 }
}
