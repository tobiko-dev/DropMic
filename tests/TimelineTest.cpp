#include "../shared/AudioTimeline.h"
#include <cassert>
#include <cstdio>
#include <vector>
int main() {
    using Frame=AudioTimeline::Frame; using Time=AudioTimeline::Time;
    AudioTimeline t{};
    const Time origin=48000ull*86400*60;
    constexpr auto delay=AudioTimeline::Delay;
    std::vector<Frame> in(5000), out(5000);
    for(unsigned i=0;i<in.size();++i) in[i]=0x40506001u+i;
    t.Read(origin,out.data(),5000); for(auto x:out) assert(x==0);
    t.Write(origin,in.data(),5000);
    t.Read(origin+delay,out.data(),5000); assert(out==in);
    t.Read(origin+delay-1,out.data(),2); assert(out[0]==0 && out[1]==in.front());
    t.Read(origin+delay+4999,out.data(),2); assert(out[0]==in.back() && out[1]==0);
    t.Read(origin+delay+AudioTimeline::Capacity,out.data(),5000); for(auto x:out) assert(x==0);
    // Bursts of very different sizes exercise independent render/capture callbacks.
    for(unsigned p=0;p<48000*8;p+=480) {
        t.Write(origin+p,in.data(),480);
        for(unsigned j=0;j<480;j+=24) {
            t.Read(origin+p+delay+j,out.data(),24);
            for(unsigned k=0;k<24;k++) assert(out[k]==in[j+k]);
        }
    }
    const Time second=origin+48000*12; t.Write(second,in.data(),480);
    t.Read(second+delay-480,out.data(),480); for(unsigned i=0;i<480;i++) assert(out[i]==0);
    t.Read(second+delay,out.data(),480); for(unsigned i=0;i<480;i++)assert(out[i]==in[i]);
    assert(AudioTimeline::FrameAt(10000000ull*60*86400,10000000)==origin);
    puts("PASS silence, first and last frames, wrap, independent readers, gaps, long uptime");
}
