import numpy as np,csv
# Independent frequency-domain solution, admittances in siemens.
rows=[]
for row in list(csv.reader(open("network.csv")))[1:]:
 m,b,mid,t,f,db=map(float,row)
 rs=38000 if m==0 else 650
 slope=100000 if m==0 else 33000
 tp=250000 if m==0 else 220000
 bp=250000 if m==0 else 1000000
 mp=10000 if m==0 else 22000
 caps=(250e-12,100e-9,47e-9) if m==0 else (470e-12,22e-9,22e-9)
 R=[(0,1,slope),(2,6,tp*(1-t/100)),(6,3,tp*t/100),(3,5,bp*(b/100)**2.2),(4,5,1 if m==0 else mp*(1-mid/100)),(4,7,mp*mid/100),(6,7,1e6),(0,7,rs)]
 def solve(w):
  Y=np.zeros((7,7),complex)
  for i,j,y in [(i,j,1/max(1,r)) for i,j,r in R]+[(0,2,1j*w*caps[0]),(1,3,1j*w*caps[1]),(1,4,1j*w*caps[2])]:
   d=np.eye(8)[i,:7]-np.eye(8)[j,:7]
   Y+=y*np.outer(d,d)
  return 20*np.log10(abs(np.linalg.solve(Y,np.eye(7)[0]/rs)[6]))
 rows.append(row+[solve(2*np.pi*f),solve(352800*np.tan(np.pi*f/176400))])
a=np.array(rows,float)
print("Max deviation against analog, warped (dB)",np.max(abs(a[:,5,None]-a[:,6:]),axis=0))
with open("validation.csv","w",newline="") as file:
 writer=csv.writer(file); writer.writerow("model,bass,mid,treble,Hz,render_dB,analog_dB,bilinear_dB".split(','));writer.writerows(rows)

