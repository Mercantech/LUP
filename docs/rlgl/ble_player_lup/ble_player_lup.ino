#include <WiFiNINA.h>
#include <ArduinoHttpClient.h>
#include <ArduinoJson.h>
#include <ArduinoBLE.h>
#include <Arduino_MKRIoTCarrier.h>
#include "secrets.h"

// Keep Wi-Fi and WSS activity between BLE scan windows.
const char HOST[] = "lup.dk";
const char GOAL_NAME[] = "RedLightGoal";
const char VERSION[] = "PLAYER V0.5 WSS";
static_assert(sizeof(RLGL_DEVICE_KEY) == 49, "Set RLGL_DEVICE_KEY in secrets.h before uploading.");
MKRIoTCarrier carrier;
WiFiSSLClient transport;
WebSocketClient ws(transport, HOST, 443);
bool carrierOK=false, bleOK=false, scanOK=false, joined=false;
String deviceId, light="idle";
unsigned long interval=750, lastReport=0, lastGoalSeen=0, lastConnect=0, lastReply=0, lastWifiAttempt=0;
const unsigned long SCAN_PAUSE=100, RETRY_DELAY=15000;
float alpha=0.2f, filtered=0;
bool first=true;
int roundId=0, place=0;
unsigned long packets=0, goalPackets=0;
int samples=0;
long sum=0;

void lights(int r,int g,int b) {
  if (!carrierOK) return;
  for(int i=0;i<5;i++) carrier.leds.setPixelColor(i,r,g,b);
  carrier.leds.show();
}
void discovered(BLEDevice d) {
  packets++;
  if(d.localName()!=GOAL_NAME) return;
  goalPackets++;
  int r=d.rssi();
  if(r < -127 || r >= 0) return;
  unsigned long now=millis();
  if(first || now-lastGoalSeen>=5000) { filtered=r; first=false; }
  else filtered=alpha*r+(1-alpha)*filtered;
  lastGoalSeen=now;
  samples++; sum+=r;
}
bool recent(unsigned long now) { return !first && now-lastGoalSeen<2000; }
void disconnectWs() {
  ws.stop(); joined=false; light="idle"; place=0;
}
bool sendText(const String& data) {
  if(ws.beginMessage(TYPE_TEXT)!=0) return false;
  size_t written=ws.print(data);
  int result=ws.endMessage();
  return written==data.length() && result==0;
}
void network(unsigned long now) {
  // Only called after BLE.stopScan(); Wi-Fi reconnects in a scan pause.
  if(deviceId.length()!=12) return;
  if(WiFi.status()!=WL_CONNECTED) {
    if(joined) disconnectWs();
    if(now-lastWifiAttempt<RETRY_DELAY) return;
    bool wifiOK=WiFi.begin(SSID,PASS)==WL_CONNECTED;
    lastWifiAttempt=millis();
    if(!wifiOK) { Serial.println("WIFI RETRY FAILED"); return; }
    lastConnect=millis()-RETRY_DELAY;
    Serial.println("WIFI RECONNECTED");
  }
  if(joined && (!ws.connected() || now-lastReply>10000)) disconnectWs();
  if(!joined) {
    if(millis()-lastConnect<RETRY_DELAY) return;
    lastConnect=millis();
    Serial.println("WSS CONNECTING");
    if(ws.begin("/api/rlgl/connect")!=0) { disconnectWs(); Serial.println("WSS FAILED"); return; }
    JsonDocument hello;
    hello["key"]=RLGL_DEVICE_KEY;
    hello["deviceId"]=deviceId;
    String msg; serializeJson(hello,msg);
    if(!sendText(msg)) { disconnectWs(); return; }
    joined=true; lastReply=millis();
    Serial.println("WSS CONNECTED");
    // Skip this window: TLS handshake may have delayed the measurement.
    return;
  }

  int count=ws.parseMessage();
  if(count>0) {
    if(count>512 || ws.messageType()!=TYPE_TEXT || !ws.isFinal()) { disconnectWs(); return; }
    String reply;
    reply.reserve(count);
    unsigned long started=millis();
    while((int)reply.length()<count && millis()-started<300) {
      int byteValue=ws.read();
      if(byteValue>=0) reply+=(char)byteValue;
      else delay(1);
    }
    if((int)reply.length()!=count) { disconnectWs(); return; }
    JsonDocument state;
    if(deserializeJson(state,reply)) { disconnectWs(); return; }
    lastReply=millis();
    light=state["light"] | "idle";
    int nextRound=state["round"] | 0;
    float newAlpha=state["alpha"] | 0.2f;
    unsigned long newInterval=state["intervalMs"] | 750UL;
    if(newAlpha>=0.05f && newAlpha<=1.0f) alpha=newAlpha;
    if(newInterval>=500 && newInterval<=2000) interval=newInterval;
    if(nextRound!=roundId) { roundId=nextRound; first=true; }
    place=state["place"] | 0;
  }
  if(!ws.connected()) { disconnectWs(); return; }
  JsonDocument report;
  if(recent(millis())) report["rssi"]=filtered; else report["rssi"]=nullptr;
  if(samples>0) report["rawRssi"]=(float)sum/samples; else report["rawRssi"]=nullptr;
  report["samples"]=samples;
  report["fresh"]=samples>0 && recent(millis());
  if(!first) report["signalAgeMs"]=millis()-lastGoalSeen; else report["signalAgeMs"]=nullptr;
  String msg; serializeJson(report,msg);
  Serial.println(msg);
  if(!sendText(msg)) disconnectWs(); else Serial.println("WSS SENT");
}
void displayStatus() {
  if(!carrierOK) return;
  bool found=recent(millis());
  if(!scanOK) lights(255,0,0);
  else if(place>0 && joined) lights(0,0,255);
  else if(joined && light=="red") lights(255,0,0);
  else if(joined && light=="green") lights(0,255,0);
  else lights(255,180,0);
  carrier.display.fillRect(30,85,180,125,0x0000);
  carrier.display.setTextColor(0xFFFF); carrier.display.setTextSize(4);
  carrier.display.setCursor(60,90);
  if(found) carrier.display.print(filtered,1); else carrier.display.print("--");
  carrier.display.setTextSize(2); carrier.display.setCursor(65,130);
  carrier.display.print(place>0 && joined ? "WINNER" : joined ? light.c_str() : "NO LINK");
  carrier.display.setTextSize(1); carrier.display.setCursor(45,165);
  carrier.display.print(scanOK?"BLE OK":"BLE FAILED");
  carrier.display.print(joined?" | WSS OK":" | WSS OFF");
  carrier.display.setCursor(55,185); carrier.display.print("Goal: "); carrier.display.print(goalPackets);
}
void setup() {
  Serial.begin(115200); delay(1500);
  Serial.println(VERSION); Serial.println(__DATE__ " " __TIME__);
  carrierOK=carrier.begin();
  if(carrierOK) {
    carrier.leds.setBrightness(40); carrier.display.fillScreen(0x0000);
    carrier.display.setTextColor(0xFFFF); carrier.display.setTextSize(3);
    carrier.display.setCursor(65,30); carrier.display.print("PLAYER");
    carrier.display.setTextSize(1); carrier.display.setCursor(65,78); carrier.display.print(VERSION);
  }
  WiFi.setTimeout(15000);
  bool wifiOK=WiFi.begin(SSID,PASS)==WL_CONNECTED;
  lastWifiAttempt=millis();
  lastConnect=millis()-RETRY_DELAY;
  ws.setHttpResponseTimeout(3000);
  Serial.println(wifiOK?"WIFI OK":"WIFI FAILED - WILL RETRY");
  bleOK=BLE.begin();
  if(bleOK) {
    deviceId=BLE.address(); deviceId.replace(":",""); deviceId.toUpperCase();
    BLE.setEventHandler(BLEDiscovered,discovered);
    scanOK=BLE.scan(false);
  }
  Serial.print("Device: "); Serial.println(deviceId);
  Serial.println(scanOK?"SCAN OK":"SCAN FAILED");
  Serial.println("Auto-connect to LUP when Wi-Fi is available.");
  if(carrierOK) { carrier.display.setTextSize(2); carrier.display.setCursor(48,60); carrier.display.print(deviceId); }
  lastReport=millis();
}
void loop() {
  if(scanOK) BLE.poll();
  if(millis()-lastReport<interval) return;
  if(scanOK) BLE.stopScan();
  network(millis());
  Serial.print(VERSION); Serial.print(" | Goal: "); Serial.print(goalPackets);
  Serial.print(" | Filtered: "); if(recent(millis())) Serial.println(filtered,1); else Serial.println("N/A");
  displayStatus();
  packets=goalPackets=0; samples=0; sum=0;
  delay(SCAN_PAUSE);
  if(bleOK) scanOK=BLE.scan(false);
  Serial.println(scanOK?"SCAN RESTARTED":"SCAN FAILED");
  lastReport=millis();
}
