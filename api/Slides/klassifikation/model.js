// Coordinates are petal length and width in millimetres. Daisy = 0, Tulip = 1.
(() => {
    'use strict';
    const train = [[14,4,0],[16,9,0],[19,5,0],[20,12,0],[23,7,0],[26,11,0],[23,14,1],[27,6,1],[29,12,1],[31,16,1],[34,9,1],[37,14,1]];
    const validation = [[25,9,1],[35,9,1],[18,6,0],[24,9,1],[29,14,1],[26,10,0],[21,12,0],[28,7,1],[25,6,0],[27,14,0]];
    const test = [[16,4,0],[23,12,0],[27,10,1],[31,15,1],[20,10,0],[26,6,1]];
    const labels = ['Marguerit','Tulipan'];
    const types = ['TN','FP','FN','TP'];
    const fmt = (n, decimals=1) => n.toFixed(decimals).replace('.',',');
    const pct = (a,b) => b ? fmt(100*a/b).replace(/,0$/,'')+' %' : '–';
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    function move(node, frames, duration=520, delay=0, easing='cubic-bezier(.2,.8,.25,1)') {
        if(node && !reduced.matches)
            node.animate(frames,{duration,delay,easing,fill:'backwards'});
    }
    function enter(node, delay=0) {
        move(node,[{transform:'translateY(17px)',opacity:0},{transform:'none',opacity:1}],380,delay);
    }
    function rank(x,y) {
        return train.map(([a,b,label],i)=>({a,b,label,id:i+1,d2:(a-x)**2+(b-y)**2}))
            .sort((a,b)=>a.d2-b.d2 || a.id-b.id);
    }
    function classify([x,y], k=5) {
        const neighbours=rank(x,y).slice(0,k);
        const votes=neighbours.reduce((sum,n)=>sum+n.label,0);
        return {neighbours,votes,score:votes/k};
    }
    function evaluate(threshold=0.5, dataset=validation, k=5) {
        const counts = {TN:0,FP:0,FN:0,TP:0};
        const rows = dataset.map(([x,y,actual],i)=>{
            const {score}=classify([x,y],k);
            const predicted = Number(score>=threshold);
            const key = types[actual*2+predicted];
            counts[key]++;
            return {id:String.fromCharCode(65+i),actual,predicted,score,key};
        });
        const {TN,FP,FN,TP}=counts;
        return {rows, counts, price:FP+4*FN, metrics:[
            pct(TN+TP,rows.length),pct(TP,TP+FP),pct(TP,TP+FN),pct(2*TP,2*TP+FN+FP)
        ]};
    }
    window.flowers = {train,validation,test,labels,types,fmt,pct,move,enter,rank,classify,evaluate};
})();
