# Bake the periodic density field for the cloud shader. Requires only PowerShell and .NET.
# Layout is raw linear RGBA8, x fastest, then y, then z, with texels at cell centers.
# Re-run with -Verify to compare the entire asset without touching the imported file.
[CmdletBinding()]
param([switch]$Verify)
$ErrorActionPreference = 'Stop'

Add-Type -CompilerOptions '/optimize+' -TypeDefinition @'
using System;
using System.Threading.Tasks;

public static class EncoreCloudVolume
{
    const int Size = 128;
    struct Vector
    {
        public double x,y,z;
        public Vector(double a,double b,double c) { x=a; y=b; z=c; }
        public double Dot(double a,double b,double c) { return x*a+y*b+z*c; }
    }

    // Fixed sequence independent of runtime changes to System.Random.
    static double Unit(ref uint seed)
    {
        seed ^= seed << 13;
        seed ^= seed >> 17;
        seed ^= seed << 5;
        return seed * (1.0 / 4294967296.0);
    }

    sealed class Grid
    {
        readonly int n, mask;
        readonly Vector[] points;

        public Grid(int cells,uint seed,bool gradients=false)
        {
            n=cells;
            mask=n-1;
            points=new Vector[n*n*n];
            for(int i=0;i<points.Length;i++)
            {
                if(gradients)
                {
                    // Project a uniform distribution inside the unit ball onto the sphere.
                    double x,y,z,sq;
                    do {
                        x=Unit(ref seed)*2-1;
                        y=Unit(ref seed)*2-1;
                        z=Unit(ref seed)*2-1;
                        sq=x*x+y*y+z*z;
                    } while(sq>1 || sq<1e-8);
                    double f=1/Math.Sqrt(sq);
                    points[i]=new Vector(x*f,y*f,z*f);
                }
                else points[i]=new Vector(Unit(ref seed),Unit(ref seed),Unit(ref seed));
            }
        }

        // Wrap only the address. Offsets for each neighbor stay in the local cell frame.
        Vector At(int x,int y,int z) { return points[(x&mask)+n*((y&mask)+n*(z&mask))]; }

        static double Fade(double t) { return t*t*t*(t*(6*t-15)+10); }
        static double Mix(double a,double b,double t) { return a+t*(b-a); }

        public double Perlin(double u,double v,double w)
        {
            double x=u*n,y=v*n,z=w*n;
            int i=(int)x,j=(int)y,k=(int)z;
            x-=i; y-=j; z-=k;
            double fx=Fade(x),fy=Fade(y),fz=Fade(z);
            double a=Mix(At(i,j,k).Dot(x,y,z),At(i+1,j,k).Dot(x-1,y,z),fx);
            double b=Mix(At(i,j+1,k).Dot(x,y-1,z),At(i+1,j+1,k).Dot(x-1,y-1,z),fx);
            double c=Mix(At(i,j,k+1).Dot(x,y,z-1),At(i+1,j,k+1).Dot(x-1,y,z-1),fx);
            double d=Mix(At(i,j+1,k+1).Dot(x,y-1,z-1),At(i+1,j+1,k+1).Dot(x-1,y-1,z-1),fx);
            return Mix(Mix(a,b,fy),Mix(c,d,fy),fz);
        }

        public double Billow(double u,double v,double w)
        {
            double x=u*n,y=v*n,z=w*n;
            int i=(int)x,j=(int)y,k=(int)z;
            x-=i; y-=j; z-=k;
            // A compact radius of one cell makes these 27 candidates exhaustive.
            double best=1;
            for(int h=-1;h<=1;h++)
            for(int b=-1;b<=1;b++)
            for(int a=-1;a<=1;a++)
            {
                Vector p=At(i+a,j+b,k+h);
                double dx=x-a-p.x,dy=y-b-p.y,dz=z-h-p.z;
                best=Math.Min(best,dx*dx+dy*dy+dz*dz);
            }
            return 1-best*(3-2*Math.Sqrt(best));
        }
    }

    static Grid[] Cells(int baseCells, uint seed)
    {
        return new[]{ new Grid(baseCells,seed), new Grid(2*baseCells,seed^0x75FCB91Bu),
            new Grid(4*baseCells,seed^0xAC0B1D3Fu) };
    }

    static double Lobes(Grid[] layers,double u,double v,double w)
    {
        return .67*layers[0].Billow(u,v,w)+.24*layers[1].Billow(u,v,w)+.09*layers[2].Billow(u,v,w);
    }

    static byte Pack(double f) { return (byte)(Math.Min(1,Math.Max(0,f))*255+.5); }

    public static byte[] Bake()
    {
        var shape=new Grid[5];
        for(int i=0;i<shape.Length;i++)shape[i]=new Grid(4<<i,0x53E49211u ^ (uint)(65537*i),true);
        var large=Cells(4,0xEDB9C2E9u);
        var mid=Cells(8,0x2C972B58u);
        var fine=Cells(16,0xCDC96D92u);
        var result=new byte[Size*Size*Size*4];
        Parallel.For(0,Size,z=>{
            double w=(z+.5)/Size;
            for(int y=0;y<Size;y++)
            for(int x=0;x<Size;x++)
            {
                double u=(x+.5)/Size,v=(y+.5)/Size;
                double amplitude=.84,r=.5;
                foreach(var layer in shape)
                {
                    r+=amplitude*layer.Perlin(u,v,w);
                    amplitude*=.52;
                }
                int offset=4*(x+Size*(y+Size*z));
                result[offset]=Pack(r);
                result[offset+1]=Pack(Lobes(large,u,v,w));
                result[offset+2]=Pack(Lobes(mid,u,v,w));
                result[offset+3]=Pack(Lobes(fine,u,v,w));
            }
        });
        return result;
    }
}
'@

$target = Join-Path $PSScriptRoot '../Assets/Resources/Encore/CloudVolume.bytes'
$volume = [EncoreCloudVolume]::Bake()
if ($Verify) {
    $stored = [IO.File]::ReadAllBytes($target)
    if (![Linq.Enumerable]::SequenceEqual($volume,$stored)) { throw 'Cloud volume differs from the baked data' }
    Write-Output "Verified all $($volume.Length) bytes"
} else {
    [IO.File]::WriteAllBytes($target, $volume)
    Write-Output "Baked $($volume.Length) bytes"
}
