using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Original arcade-style auto-scrolling space shooter. Everything is drawn at runtime.
public sealed class MoonlitRun : MonoBehaviour
{
    const float TopEdge = 4.25f, BottomEdge = -4.15f;
    float ScreenLeft => -Camera.main.orthographicSize * Camera.main.aspect;
    float ScreenRight => Camera.main.orthographicSize * Camera.main.aspect;
    float ShipStartX => ScreenLeft + .62f;
    enum EnemyKind { Scout, Hunter, Bomber }
    enum PickupKind { Weapon, Repair, Nova }
    sealed class Foe { public Transform t; public SpriteRenderer r; public EnemyKind kind; public float hp, age, fireAt, phase; }
    sealed class Shot { public Transform t; public Vector2 v; public float life, damage; public bool friendly, grazed; }
    sealed class Drop { public Transform t; public PickupKind kind; public float age; }
    sealed class Backdrop { public Transform t; public float speed, resetX; }
    sealed class Hazard { public Transform t; public SpriteRenderer r; public float radius, age; }

    static Sprite shipSprite, scoutSprite, hunterSprite, bomberSprite, bossSprite, shotSprite, hostileSprite, starSprite, rockSprite, crystalSprite, ringSprite;
    readonly List<Foe> foes = new List<Foe>();
    readonly List<Shot> shots = new List<Shot>();
    readonly List<Drop> drops = new List<Drop>();
    readonly List<Backdrop> scenery = new List<Backdrop>();
    readonly List<Hazard> hazards = new List<Hazard>();
    Transform ship, boss, cameraRig, thruster;
    SpriteRenderer shipRenderer, bossRenderer;
    AudioSource sfxSource, musicSource;
    AudioClip[] sfx = new AudioClip[6];
    AudioClip lobbyMusic, flightMusic;
    Rigidbody2D unusedBody;
    Text scoreText, statusText, calloutText, bossTitle, lobbyBestText, resultTitle, resultStats;
    Transform gameHudRoot, lobbyRoot, resultRoot;
    RectTransform launchButton, retryButton, lobbyButton;
    Image bossFill, bossBack, dashFill, weaponPip1, weaponPip2;
    float elapsed, spawnTimer, hazardTimer, fireTimer, dashCooldown, dashDuration, invincible, comboTimer, calloutTimer, bossFireTimer, bossMoveTimer, shake, scrollSpeed;
    int score, lives = 3, weaponLevel = 1, combo, bestCombo, kills;
    float bossHp, bossMaxHp = 100f;
    bool inLobby = true, bossActive, bossDefeated, gameOver, wonRun;
    Vector2 lastMoveDirection = Vector2.right, dashDirection = Vector2.right;
    Vector3 cameraHome;
    Color cyan = new Color(.33f, .94f, .96f), gold = new Color(1f, .77f, .34f), coral = new Color(1f, .34f, .43f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { if (SceneManager.GetActiveScene().name == "MoonlitRun" && FindFirstObjectByType<MoonlitRun>() == null) new GameObject("STARWAVE - arcade flight").AddComponent<MoonlitRun>(); }

    void Start()
    {
        Application.targetFrameRate = 120;Application.runInBackground=true;
        if (Camera.main == null) { var c = new GameObject("Main Camera").AddComponent<Camera>(); c.tag = "MainCamera"; }
        Camera.main.orthographic = true; Camera.main.orthographicSize = 5.3f; Camera.main.backgroundColor = new Color(.025f,.045f,.12f);if(Camera.main.GetComponent<AudioListener>()==null)Camera.main.gameObject.AddComponent<AudioListener>();
        cameraRig = Camera.main.transform; cameraHome = new Vector3(0,0,-10); cameraRig.position = cameraHome;
        BuildSprites(); BuildBackdrop(); BuildShip(); BuildHud(); BuildLobby(); BuildResults(); BuildAudio();
        ShowLobby();
    }

    Sprite Pixel(int w, int h, System.Func<int,int,Color> paint)
    {
        var tex = new Texture2D(w,h,TextureFormat.RGBA32,false); tex.filterMode = FilterMode.Point; tex.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color[w*h]; for(int y=0;y<h;y++) for(int x=0;x<w;x++) pixels[y*w+x] = paint(x,y);
        tex.SetPixels(pixels); tex.Apply(); return Sprite.Create(tex,new Rect(0,0,w,h),new Vector2(.5f,.5f),16);
    }
    Sprite Solid(Color c) => Pixel(8,8,(x,y)=>c);
    Sprite Circle(Color c, float inner = 0f)
    { return Pixel(32,32,(x,y)=> { float d=Vector2.Distance(new Vector2(x,y),new Vector2(15.5f,15.5f))/15.5f; return d<=1f && d>=inner?c:Color.clear; }); }
    void BuildSprites()
    {
        if(shipSprite != null) return;
        shipSprite = Pixel(40,28,(x,y)=> {
            float cy=13.5f, halfWidth=Mathf.Lerp(12f,1.5f,Mathf.Clamp01((x-3f)/32f));
            if(x>=3&&x<=35&&Mathf.Abs(y-cy)<=halfWidth) {
                if(x>=31) return new Color(1f,.9f,.67f);
                if(x>=20&&Mathf.Abs(y-cy)<3) return new Color(.58f,.96f,1f);
                if(x<13&&Mathf.Abs(y-cy)>4) return new Color(.98f,.42f,.38f);
                return x<8?new Color(.75f,.86f,1f):new Color(.28f,.8f,.95f);
            }
            if(x<9&&((y>=1&&y<=5)||(y>=22&&y<=26))) return new Color(.94f,.51f,.43f);
            if(x<6&&((y<=3)||(y>=24))) return new Color(1f,.75f,.37f);
            return Color.clear;
        });
        // Enemies are angular neon-purple machines; hazards keep their rough amber-rock look.
        scoutSprite = Pixel(36,28,(x,y)=> {float cy=13.5f,wing=Mathf.Lerp(2.2f,8f,Mathf.Clamp01((x-3f)/20f));if(x>=3&&x<=27&&Mathf.Abs(y-cy)<wing)return (x+y)%6==0?new Color(1f,.42f,.82f):new Color(.59f,.12f,.61f);if(x>=17&&x<=33&&Mathf.Abs(y-cy)<(x-14)*.33f)return new Color(.92f,.28f,.7f);if(x>=26&&Mathf.Abs(y-cy)<2)return new Color(1f,.96f,1f);return Color.clear;});
        hunterSprite = Pixel(36,30,(x,y)=> {float cy=14.5f,dy=Mathf.Abs(y-cy);if(x>=3&&x<=30&&dy<Mathf.Lerp(2f,10f,Mathf.Clamp01((x-3f)/18f))&&x<25)return (x+y)%7==0?new Color(1f,.48f,.87f):new Color(.42f,.1f,.53f);if(x>=10&&x<=27&&dy<4)return new Color(.86f,.19f,.61f);if(x>=21&&x<=34&&dy<Mathf.Lerp(5f,1f,(x-21f)/13f))return new Color(1f,.26f,.69f);if(x>=17&&x<=22&&dy<2)return new Color(.88f,1f,1f);return Color.clear;});
        bomberSprite = Pixel(36,34,(x,y)=> {float dx=(x-18f)/13f,dy=(y-17f)/12f,d=dx*dx+dy*dy;if(d<1f&&d>.32f)return (x/4+y/4)%2==0?new Color(.45f,.17f,.72f):new Color(.7f,.24f,.86f);if(d<=.32f)return new Color(1f,.45f,.87f);if(x<8&&Mathf.Abs(y-17)<3)return new Color(.98f,.18f,.56f);if(x>28&&Mathf.Abs(y-17)<2)return new Color(.9f,.98f,1f);return Color.clear;});
        bossSprite = Pixel(64,56,(x,y)=> {float dx=(x-31.5f)/31,dy=(y-27.5f)/25,d=dx*dx+dy*dy;if(d<1&&d>.76f)return new Color(.95f,.3f,.52f);if(d<=.76f){if(d<.12f)return new Color(1f,.88f,.61f);if((x+y)%9<2)return new Color(.48f,.2f,.53f);return new Color(.57f,.29f,.69f);}if(x>48&&Mathf.Abs(y-27.5f)<3)return gold;return Color.clear;});
        shotSprite = Circle(new Color(.56f,1f,1f)); hostileSprite = Circle(new Color(1f,.38f,.55f)); starSprite = Solid(new Color(.61f,.8f,1f));
        rockSprite = Pixel(32,32,(x,y)=>{float dx=x-15.5f,dy=y-15.5f,a=Mathf.Atan2(dy,dx),d=Mathf.Sqrt(dx*dx+dy*dy),edge=11f+1.7f*Mathf.Sin(a*5f)+1.1f*Mathf.Cos(a*3f);if(d>edge)return Color.clear;return (x/5+y/5)%2==0?new Color(.36f,.43f,.67f):new Color(.25f,.32f,.55f);});
        crystalSprite = Pixel(20,24,(x,y)=>Mathf.Abs(x-9.5f)<Mathf.Min(y,23-y)*.63f?gold:Color.clear); ringSprite = Circle(new Color(.8f,.95f,1f),.82f);
    }
    GameObject SpriteObj(string name, Sprite sprite, Vector3 at, int order, Vector3 size)
    { var o=new GameObject(name);o.transform.position=at;o.transform.localScale=size;var sr=o.AddComponent<SpriteRenderer>();sr.sprite=sprite;sr.sortingOrder=order;return o; }
    void BuildBackdrop()
    {
        var sky=SpriteObj("Velvet nebula",Solid(new Color(.035f,.065f,.16f)),new Vector3(0,0,9),-30,new Vector3(70,30,1));
        for(int i=0;i<90;i++) {float x=Random.Range(-15f,15f),y=Random.Range(-7f,7f),s=Random.Range(.035f,.11f);var a=SpriteObj("Distant star",starSprite,new Vector3(x,y,7),-20,Vector3.one*s);scenery.Add(new Backdrop{t=a.transform,speed=Random.Range(.05f,.12f),resetX=Random.Range(13f,19f)});}
        for(int i=0;i<30;i++) {float x=Random.Range(-15f,15f),y=Random.Range(-5.8f,5.8f),w=Random.Range(.35f,1.1f);var line=SpriteObj("Warp streak",Solid(new Color(.34f,.68f,1f,.5f)),new Vector3(x,y,6.5f),-17,new Vector3(w,.025f,1));scenery.Add(new Backdrop{t=line.transform,speed=Random.Range(.42f,.66f),resetX=Random.Range(14f,20f)});}
        for(int i=0;i<9;i++) {float x=-13+i*3.4f,y=Random.Range(-5f,5f),s=Random.Range(.35f,.8f);var r=SpriteObj("Distant asteroid",rockSprite,new Vector3(x,y,6),-15,Vector3.one*s);scenery.Add(new Backdrop{t=r.transform,speed=Random.Range(.22f,.4f),resetX=Random.Range(15f,20f)});}
        var planet=SpriteObj("Distant moon",Circle(new Color(.12f,.18f,.37f)),new Vector3(5.5f,3.3f,8),-12,new Vector3(2.4f,2.4f,1));
        var halo=SpriteObj("Moon halo",ringSprite,planet.transform.position+new Vector3(0,0,-.1f),-11,new Vector3(3.8f,3.8f,1));
    }
    void BuildShip()
    {
        var o=SpriteObj("Player - Kite",shipSprite,new Vector3(ShipStartX,0,0),20,Vector3.one*.85f);ship=o.transform;shipRenderer=o.GetComponent<SpriteRenderer>();var flame=SpriteObj("Afterburner",Solid(new Color(1f,.58f,.25f)),ship.position+Vector3.left*.72f,19,new Vector3(.65f,.3f,1));thruster=flame.transform;thruster.SetParent(ship,false);thruster.localPosition=new Vector3(-.72f,0,0);
    }
    Text MakeText(Transform parent,string value,Vector2 at,Vector2 size,int font,TextAnchor align,Color color)
    {var o=new GameObject("Text");o.transform.SetParent(parent,false);var rt=o.AddComponent<RectTransform>();rt.anchorMin=rt.anchorMax=new Vector2(.5f,.5f);rt.pivot=new Vector2(.5f,.5f);rt.anchoredPosition=at;rt.sizeDelta=size;var t=o.AddComponent<Text>();t.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");t.text=value;t.fontSize=font;t.alignment=align;t.color=color;t.fontStyle=FontStyle.Bold;return t;}
    Image Panel(Transform parent,Vector2 at,Vector2 size,Color c)
    {var o=new GameObject("Light panel");o.transform.SetParent(parent,false);var r=o.AddComponent<RectTransform>();r.anchorMin=r.anchorMax=new Vector2(.5f,.5f);r.pivot=new Vector2(.5f,.5f);r.anchoredPosition=at;r.sizeDelta=size;var im=o.AddComponent<Image>();im.color=c;return im;}
    Transform MakeFullscreenRoot(Transform parent,string name)
    {var o=new GameObject(name);o.transform.SetParent(parent,false);var r=o.AddComponent<RectTransform>();r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=Vector2.zero;r.offsetMax=Vector2.zero;return o.transform;}
    RectTransform MenuButton(Transform parent,string label,Vector2 at,Vector2 size,Color color)
    {var o=new GameObject(label);o.transform.SetParent(parent,false);var r=o.AddComponent<RectTransform>();r.anchorMin=r.anchorMax=new Vector2(.5f,.5f);r.pivot=new Vector2(.5f,.5f);r.anchoredPosition=at;r.sizeDelta=size;var image=o.AddComponent<Image>();image.color=color;var textObject=new GameObject("Label");textObject.transform.SetParent(o.transform,false);var tr=textObject.AddComponent<RectTransform>();tr.anchorMin=Vector2.zero;tr.anchorMax=Vector2.one;tr.offsetMin=tr.offsetMax=Vector2.zero;var t=textObject.AddComponent<Text>();t.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");t.text=label;t.fontSize=20;t.fontStyle=FontStyle.Bold;t.alignment=TextAnchor.MiddleCenter;t.color=new Color(.025f,.055f,.11f);return r;}
    void BuildLobby()
    {
        lobbyRoot=MakeFullscreenRoot(gameHudRoot.parent,"Main Lobby");
        Panel(lobbyRoot,Vector2.zero,new Vector2(2200,1400),new Color(.012f,.025f,.075f,.94f));
        MakeText(lobbyRoot,"STARWAVE",new Vector2(0,115),new Vector2(620,80),54,TextAnchor.MiddleCenter,new Color(.66f,.95f,1));
        MakeText(lobbyRoot,"LAST FLIGHT   /   ARCADE FLIGHT SYSTEM",new Vector2(0,66),new Vector2(600,38),18,TextAnchor.MiddleCenter,gold);
        MakeText(lobbyRoot,"The belt is moving. Keep your hull intact. Take down the Eclipse Manta.",new Vector2(0,28),new Vector2(760,38),18,TextAnchor.MiddleCenter,new Color(.75f,.84f,.98f));
        launchButton=MenuButton(lobbyRoot,"LAUNCH RUN    [ ENTER ]",new Vector2(0,-28),new Vector2(360,64),cyan);
        lobbyBestText=MakeText(lobbyRoot,"PERSONAL BEST   000000",new Vector2(0,-82),new Vector2(460,32),20,TextAnchor.MiddleCenter,gold);
        MakeText(lobbyRoot,"MOVE  WASD / ARROWS      AUTO FIRE      RAPID FIRE  SPACE      DASH  SHIFT",new Vector2(0,-135),new Vector2(850,34),18,TextAnchor.MiddleCenter,new Color(.82f,.9f,1));
        MakeText(lobbyRoot,"DODGE THE ASTEROIDS  /  CHAIN KILLS  /  SURVIVE THE BOSS",new Vector2(0,-174),new Vector2(780,30),15,TextAnchor.MiddleCenter,new Color(.52f,.68f,.84f));
    }
    void BuildResults()
    {
        resultRoot=MakeFullscreenRoot(gameHudRoot.parent,"Flight Results");
        Panel(resultRoot,Vector2.zero,new Vector2(2200,1400),new Color(.012f,.025f,.075f,.96f));
        resultTitle=MakeText(resultRoot,"FLIGHT ENDED",new Vector2(0,112),new Vector2(620,70),42,TextAnchor.MiddleCenter,coral);
        resultStats=MakeText(resultRoot,"SCORE  000000",new Vector2(0,10),new Vector2(700,160),24,TextAnchor.MiddleCenter,new Color(.85f,.93f,1));
        retryButton=MenuButton(resultRoot,"FLY AGAIN    [ ENTER ]",new Vector2(-155,-105),new Vector2(300,58),cyan);
        lobbyButton=MenuButton(resultRoot,"MAIN LOBBY    [ ESC ]",new Vector2(155,-105),new Vector2(300,58),new Color(.82f,.72f,1));
        MakeText(resultRoot,"R  QUICK RESTART",new Vector2(0,-164),new Vector2(300,24),13,TextAnchor.MiddleCenter,new Color(.5f,.63f,.79f));
    }
    void BuildAudio()
    {
        sfxSource=gameObject.AddComponent<AudioSource>();sfxSource.playOnAwake=false;sfxSource.spatialBlend=0;sfxSource.volume=.9f;sfxSource.mute=false;
        musicSource=gameObject.AddComponent<AudioSource>();musicSource.playOnAwake=false;musicSource.spatialBlend=0;musicSource.loop=true;musicSource.volume=.32f;musicSource.mute=false;
        lobbyMusic=MakeMusic("Starwave - lobby ambience",false);flightMusic=MakeMusic("Starwave - flight drive",true);
        sfx[0]=MakeTone("Ion shot",.105f,1150,430,0);
        sfx[1]=MakeTone("Phase dash",.2f,260,1150,0);
        sfx[2]=MakeTone("Hull impact",.3f,210,58,2);
        sfx[3]=MakeTone("Power cell",.24f,510,1350,1);
        sfx[4]=MakeTone("Boss warning",.8f,430,900,3);
        sfx[5]=MakeTone("Enemy burst",.42f,180,45,2);
    }
    AudioClip MakeMusic(string clipName,bool driving)
    {
        const int rate=22050;const float duration=8f;int count=rate*(int)duration;float[] samples=new float[count];
        float bpm=driving?120f:90f,beat=60f/bpm;int[] roots={43,48,45,50};int[] lead={0,7,12,7,3,7,10,7};
        for(int i=0;i<count;i++)
        {
            float t=i/(float)rate,barBeat=t/beat,bar=driving?barBeat/4f:barBeat/3f;int chord=(int)bar%4;
            float root=440f*Mathf.Pow(2f,(roots[chord]-69)/12f);float beatPhase=barBeat-Mathf.Floor(barBeat);
            float pad=(Mathf.Sin(2*Mathf.PI*root*t)+.58f*Mathf.Sin(2*Mathf.PI*root*1.5f*t)+.35f*Mathf.Sin(2*Mathf.PI*root*2f*t))*.13f;
            float bass=Mathf.Sin(2*Mathf.PI*root*.5f*t)*.1f;
            float noteStep=barBeat*(driving?2f:1f);int noteIndex=(int)noteStep%lead.Length;float noteT=(noteStep-Mathf.Floor(noteStep))*(beat/(driving?2f:1f));
            float noteHz=root*Mathf.Pow(2f,lead[noteIndex]/12f),pluck=Mathf.Sin(2*Mathf.PI*noteHz*t)*Mathf.Exp(-noteT*(driving?5f:3f))*(driving?.12f:.055f);
            float pulse=0f;if(driving){float kickT=beatPhase*beat;pulse=Mathf.Sin(2*Mathf.PI*(72f-35f*kickT)*kickT)*Mathf.Exp(-kickT*15f)*.16f;}
            float fade=Mathf.Min(1f,Mathf.Min(t/.12f,(duration-t)/.12f));samples[i]=Mathf.Clamp((pad+bass+pluck+pulse)*fade,-.85f,.85f);
        }
        var clip=AudioClip.Create(clipName,count,1,rate,false);clip.SetData(samples,0);return clip;
    }
    void SetMusic(AudioClip clip)
    {
        if(musicSource==null||clip==null)return;
        if(musicSource.clip==clip&&musicSource.isPlaying)return;
        musicSource.Stop();musicSource.enabled=true;musicSource.clip=clip;musicSource.loop=true;musicSource.volume=.75f;musicSource.Play();
    }
    AudioClip MakeTone(string name,float duration,float startHz,float endHz,int shape)
    {
        const int rate=22050;int count=Mathf.CeilToInt(rate*duration);float[] samples=new float[count];double phase=0;var random=new System.Random(name.GetHashCode());
        for(int i=0;i<count;i++){float t=i/(float)rate,u=i/(float)count,frequency=Mathf.Lerp(startHz,endHz,u);phase+=2.0*System.Math.PI*frequency/rate;float sine=(float)System.Math.Sin(phase),wave=sine;if(shape==1)wave=Mathf.Sign(sine);else if(shape==2)wave=(float)(random.NextDouble()*2.0-1.0)*.52f+sine*.48f;else if(shape==3)wave=sine*(.68f+.32f*Mathf.Sin(t*31f));float env=Mathf.Clamp01(t/.008f)*Mathf.Clamp01((duration-t)/.07f);samples[i]=wave*env*.58f;}
        var clip=AudioClip.Create(name,count,1,rate,false);clip.SetData(samples,0);return clip;
    }
    void PlaySfx(int id,float volume=1f){if(sfxSource!=null&&id>=0&&id<sfx.Length&&sfx[id]!=null)sfxSource.PlayOneShot(sfx[id],volume);}
    bool Clicked(RectTransform target)
    {var mouse=Mouse.current;return target&&mouse!=null&&mouse.leftButton.wasPressedThisFrame&&RectTransformUtility.RectangleContainsScreenPoint(target,mouse.position.ReadValue(),null);}
    void ShowLobby()
    {inLobby=true;gameOver=false;gameHudRoot.gameObject.SetActive(false);resultRoot.gameObject.SetActive(false);lobbyRoot.gameObject.SetActive(true);lobbyBestText.text="PERSONAL BEST   "+PlayerPrefs.GetInt("StarwaveBest",0).ToString("000000");cameraRig.position=cameraHome;SetMusic(lobbyMusic);}
    void ShowResults(bool victory)
    {inLobby=false;gameOver=true;wonRun=victory;gameHudRoot.gameObject.SetActive(false);lobbyRoot.gameObject.SetActive(false);resultRoot.gameObject.SetActive(true);int best=Mathf.Max(PlayerPrefs.GetInt("StarwaveBest",0),score);PlayerPrefs.SetInt("StarwaveBest",best);PlayerPrefs.Save();resultTitle.text=victory?"SECTOR CLEARED":"FLIGHT ENDED";resultTitle.color=victory?gold:coral;resultStats.text="SCORE   "+score.ToString("000000")+"\nPERSONAL BEST   "+best.ToString("000000")+"\nENEMIES DOWN   "+kills+"     /     BEST COMBO   x"+Mathf.Max(1,bestCombo)+"\nFLIGHT TIME   "+elapsed.ToString("0")+" SEC";SetMusic(lobbyMusic);}
    void BuildHud()
    {
        var canvas=new GameObject("STARWAVE HUD").AddComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=30;canvas.gameObject.AddComponent<CanvasScaler>().uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;canvas.gameObject.AddComponent<GraphicRaycaster>();
        gameHudRoot=MakeFullscreenRoot(canvas.transform,"Flight HUD");
        Panel(gameHudRoot,new Vector2(0,200),new Vector2(1000,82),new Color(.015f,.025f,.075f,.82f));
        MakeText(gameHudRoot,"STARWAVE   /   LAST FLIGHT",new Vector2(-250,218),new Vector2(300,32),22,TextAnchor.MiddleLeft,new Color(.65f,.9f,1));
        scoreText=MakeText(gameHudRoot,"SCORE  000000     x1",new Vector2(-250,184),new Vector2(300,32),21,TextAnchor.MiddleLeft,new Color(1f,.88f,.65f));
        statusText=MakeText(gameHudRoot,"HULL  |||   GUN I   SPEED 15",new Vector2(245,200),new Vector2(390,36),17,TextAnchor.MiddleRight,new Color(.8f,.95f,1));
        calloutText=MakeText(gameHudRoot,"",new Vector2(0,65),new Vector2(700,100),24,TextAnchor.MiddleCenter,gold);
        MakeText(gameHudRoot,"W / S OR UP / DOWN  DODGE      SPACE  FIRE      SHIFT  DASH",new Vector2(0,-205),new Vector2(800,32),18,TextAnchor.MiddleCenter,new Color(.7f,.82f,1));
        dashFill=Panel(gameHudRoot,new Vector2(0,-178),new Vector2(130,5),cyan);
        bossTitle=MakeText(gameHudRoot,"",new Vector2(0,167),new Vector2(500,26),15,TextAnchor.MiddleCenter,coral);
        bossBack=Panel(gameHudRoot,new Vector2(0,145),new Vector2(440,8),new Color(.12f,.12f,.22f,.9f));
        bossFill=Panel(gameHudRoot,new Vector2(-220,145),new Vector2(440,8),coral);
        bossFill.rectTransform.pivot=new Vector2(0,.5f);bossFill.rectTransform.anchorMin=bossFill.rectTransform.anchorMax=new Vector2(.5f,.5f);bossFill.rectTransform.anchoredPosition=new Vector2(-220,145);bossFill.gameObject.SetActive(false);bossBack.gameObject.SetActive(false);bossTitle.gameObject.SetActive(false);
        weaponPip1=Panel(gameHudRoot,new Vector2(392,-23),new Vector2(8,8),gold);weaponPip2=Panel(gameHudRoot,new Vector2(405,-23),new Vector2(8,8),gold);weaponPip1.gameObject.SetActive(false);weaponPip2.gameObject.SetActive(false);
    }
    void Announce(string text,float duration=1.4f){calloutText.text=text;calloutTimer=duration;}
    void Update()
    {
        float dt=Time.deltaTime;var k=Keyboard.current;
        if(musicSource!=null&&musicSource.enabled&&musicSource.clip!=null&&!musicSource.isPlaying&&!AudioListener.pause)musicSource.Play();
        if(inLobby){if(Clicked(launchButton)||(k!=null&&(k.enterKey.wasPressedThisFrame||k.numpadEnterKey.wasPressedThisFrame||k.spaceKey.wasPressedThisFrame)))BeginRun();return;}
        if(gameOver){if(Clicked(retryButton)||(k!=null&&(k.rKey.wasPressedThisFrame||k.enterKey.wasPressedThisFrame||k.spaceKey.wasPressedThisFrame)))BeginRun();else if(Clicked(lobbyButton)||(k!=null&&k.escapeKey.wasPressedThisFrame))ShowLobby();return;}
        elapsed+=dt;scrollSpeed=15f+Mathf.Min(8f,elapsed*.22f);
        Vector2 move=k==null?Vector2.zero:new Vector2((k.dKey.isPressed||k.rightArrowKey.isPressed?1:0)-(k.aKey.isPressed||k.leftArrowKey.isPressed?1:0),(k.wKey.isPressed||k.upArrowKey.isPressed?1:0)-(k.sKey.isPressed||k.downArrowKey.isPressed?1:0));
        if(move.sqrMagnitude>1)move.Normalize();
        if(move.sqrMagnitude>.01f)lastMoveDirection=move.normalized;
        dashCooldown=Mathf.Max(0,dashCooldown-dt);dashDuration=Mathf.Max(0,dashDuration-dt);invincible=Mathf.Max(0,invincible-dt);comboTimer=Mathf.Max(0,comboTimer-dt);calloutTimer=Mathf.Max(0,calloutTimer-dt);
        if(comboTimer<=0)combo=0;
        if(k!=null&&k.leftShiftKey.wasPressedThisFrame&&dashCooldown<=0){dashDuration=.27f;dashCooldown=2.1f;dashDirection=move.sqrMagnitude>.01f?move.normalized:lastMoveDirection;invincible=Mathf.Max(invincible,.4f);Announce("PHASE DASH",.45f);PlaySfx(1);}
        Vector2 velocity=dashDuration>0?dashDirection*19f:move*8.5f;ship.position+=new Vector3(velocity.x,velocity.y,0)*dt;ship.position=new Vector3(Mathf.Clamp(ship.position.x,ScreenLeft+.48f,ScreenRight-.48f),Mathf.Clamp(ship.position.y,BottomEdge,TopEdge),0);thruster.localScale=new Vector3(.65f,.75f+Mathf.Sin(Time.time*32f)*.23f,1);
        shipRenderer.color=invincible>0&&Mathf.Sin(Time.time*34)>0?new Color(1,1,1,.42f):Color.white;
        bool rapidFire=k!=null&&k.spaceKey.isPressed;fireTimer-=dt;if(fireTimer<=0){Fire();fireTimer=rapidFire?(weaponLevel>=3?.085f:weaponLevel==2?.11f:.14f):(weaponLevel>=3?.15f:weaponLevel==2?.2f:.28f);}
        UpdateBackdrop(dt);UpdateHazards(dt);UpdateFoes(dt);UpdateShots(dt);UpdateDrops(dt);UpdateBoss(dt);UpdateStatus(dt);
    }
    void Fire()
    {
        PlaySfx(0,.72f);
        if(weaponLevel==1) PlayerShot(ship.position+Vector3.right*.72f,0);
        else if(weaponLevel==2){PlayerShot(ship.position+Vector3.right*.65f,.08f);PlayerShot(ship.position+Vector3.right*.65f,-.08f);}
        else {PlayerShot(ship.position+Vector3.right*.62f,.16f);PlayerShot(ship.position+Vector3.right*.75f,0);PlayerShot(ship.position+Vector3.right*.62f,-.16f);}
        var flash=SpriteObj("Muzzle spark",shotSprite,ship.position+Vector3.right*.77f,11,Vector3.one*.38f);Destroy(flash,.045f);
    }
    void PlayerShot(Vector3 p,float yoff)
    {var o=SpriteObj("Ion bolt",shotSprite,p+new Vector3(0,yoff,0),24,new Vector3(.58f,.3f,1));o.GetComponent<SpriteRenderer>().color=new Color(.65f,1f,1f);shots.Add(new Shot{t=o.transform,v=new Vector2(17f, yoff*14f),life=1.1f,damage=weaponLevel==3?1.4f:1f,friendly=true});}
    void HostileShot(Vector3 p,Vector2 direction,float speed=5.6f)
    {var o=SpriteObj("Enemy pulse",hostileSprite,p,22,new Vector3(.43f,.43f,1));Vector2 v=direction.normalized*speed;shots.Add(new Shot{t=o.transform,v=v,life=99f,damage=1,friendly=false});}
    void UpdateBackdrop(float dt)
    {foreach(var b in scenery){if(!b.t)continue;b.t.position+=Vector3.left*(scrollSpeed*b.speed)*dt;if(b.t.position.x<-13)b.t.position=new Vector3(b.resetX,Random.Range(-7f,7f),b.t.position.z);}}
    void UpdateHazards(float dt)
    {
        hazardTimer-=dt;
        if(hazardTimer<=0&&!bossActive&&!bossDefeated){if(elapsed>10&&Random.value<.32f){float y=Random.Range(-1.6f,1.6f);SpawnHazard(Mathf.Clamp(y-1.65f,-3.4f,3.4f));SpawnHazard(Mathf.Clamp(y+1.65f,-3.4f,3.4f));}else SpawnHazard(Random.Range(-3.35f,3.35f));hazardTimer=Mathf.Lerp(1.5f,.95f,Mathf.Clamp01(elapsed/40f))*Random.Range(.82f,1.18f);}
        for(int i=hazards.Count-1;i>=0;i--){var h=hazards[i];if(!h.t){hazards.RemoveAt(i);continue;}h.age+=dt;h.t.position+=Vector3.left*(scrollSpeed*.72f)*dt;h.t.Rotate(0,0,65*dt);if(h.age<.55f)h.r.color=Color.Lerp(new Color(1f,.55f,.34f),Color.white,Mathf.PingPong(h.age*5f,1f));else h.r.color=Color.white;if(h.t.position.x<-7){Destroy(h.t.gameObject);hazards.RemoveAt(i);continue;}if(invincible<=0&&Vector2.Distance(h.t.position,ship.position)<h.radius+.48f){Destroy(h.t.gameObject);hazards.RemoveAt(i);HitPlayer();}}
    }
    void SpawnHazard(float y)
    {float size=Random.Range(1.05f,1.35f),radius=.65f*size;var o=SpriteObj("Collision asteroid",rockSprite,new Vector3(9f,y,0),9,Vector3.one*size);var r=o.GetComponent<SpriteRenderer>();r.color=new Color(1f,.55f,.34f);hazards.Add(new Hazard{t=o.transform,r=r,radius=radius});}
    void SpawnFoe()
    {
        EnemyKind kind=(EnemyKind)Random.Range(0,3);Sprite sp=kind==EnemyKind.Scout?scoutSprite:kind==EnemyKind.Hunter?hunterSprite:bomberSprite;
        var o=SpriteObj(kind==EnemyKind.Scout?"Skitter drone":kind==EnemyKind.Hunter?"Swoop interceptor":"Pulse bomber",sp,new Vector3(12.5f,Random.Range(-3.5f,3.5f),0),18,kind==EnemyKind.Bomber?Vector3.one*1.25f:Vector3.one*1.15f);
        var f=new Foe{t=o.transform,r=o.GetComponent<SpriteRenderer>(),kind=kind,hp=kind==EnemyKind.Bomber?4:kind==EnemyKind.Hunter?3:2,age=Random.Range(0f,5f),fireAt=Random.Range(.6f,2f),phase=Random.Range(0f,6.28f)};foes.Add(f);
    }
    void UpdateFoes(float dt)
    {
        if(!bossActive&&!bossDefeated){spawnTimer-=dt;if(spawnTimer<=0){SpawnFoe();float pace=Mathf.Lerp(1.45f,.7f,Mathf.Clamp01(elapsed/45));spawnTimer=pace*Random.Range(.72f,1.25f);}}
        for(int i=foes.Count-1;i>=0;i--){var f=foes[i];if(!f.t){foes.RemoveAt(i);continue;}f.age+=dt;float dx=(f.kind==EnemyKind.Bomber?3.5f:f.kind==EnemyKind.Hunter?4.1f:5.0f)+scrollSpeed*.4f;
            float y=f.t.position.y;if(f.kind==EnemyKind.Hunter){y=Mathf.MoveTowards(y,ship.position.y,dt*(1.7f+Mathf.Sin(f.age*2)*.5f));f.t.position+=Vector3.left*dx*dt;}
            else {f.t.position+=Vector3.left*dx*dt;y+=Mathf.Sin(f.age*2.3f+f.phase)*dt*(f.kind==EnemyKind.Bomber?1.8f:2.5f);}
            f.t.position=new Vector3(f.t.position.x,y,0);f.r.transform.rotation=Quaternion.Euler(0,0,Mathf.Sin(f.age*3)*8);
            if(f.kind!=EnemyKind.Scout){f.fireAt-=dt;if(f.fireAt<=0&&f.t.position.x<7){HostileShot(f.t.position,((Vector2)ship.position-(Vector2)f.t.position).normalized, f.kind==EnemyKind.Bomber?4.2f:5.2f);f.fireAt=f.kind==EnemyKind.Bomber?1.65f:2.3f;}}
            if(f.t.position.x<-6){Destroy(f.t.gameObject);foes.RemoveAt(i);}
            else if(invincible<=0&&Vector2.Distance(f.t.position,ship.position)<.76f){RemoveFoe(i,true);HitPlayer();}
        }
    }
    void RemoveFoe(int index,bool collided)
    {if(index<0||index>=foes.Count)return;var f=foes[index];Vector3 at=f.t?f.t.position:ship.position+Vector3.right*2;if(f.t)Destroy(f.t.gameObject);foes.RemoveAt(index);if(collided)return;PlaySfx(5,.35f);kills++;combo=Mathf.Min(9,combo+1);bestCombo=Mathf.Max(bestCombo,combo);comboTimer=3.2f;score+=(100+combo*25)*Mathf.Max(1,Mathf.Min(5,1+combo/2));if(Random.value<.19f)DropPickup(at);Burst(at,cyan,8);}
    void UpdateShots(float dt)
    {
        for(int i=shots.Count-1;i>=0;i--){var s=shots[i];if(!s.t){shots.RemoveAt(i);continue;}s.life-=dt;s.t.position+=new Vector3(s.v.x,s.v.y,0)*dt;
            if(s.friendly){bool hit=false;for(int j=foes.Count-1;j>=0;j--)if(foes[j].t&&Vector2.Distance(s.t.position,foes[j].t.position)<.62f){foes[j].hp-=s.damage;Burst(s.t.position,cyan,3);if(foes[j].hp<=0)RemoveFoe(j,false);hit=true;break;}
                if(!hit&&bossActive&&boss&&Vector2.Distance(s.t.position,boss.position)<1.85f){bossHp-=s.damage;hit=true;if(bossHp<=0)DefeatBoss();}
                if(hit||s.life<=0||s.t.position.x>10)DestroyShot(i);
            }else {float near=Vector2.Distance(s.t.position,ship.position);if(invincible<=0&&near<.48f){DestroyShot(i);HitPlayer();}else {if(!s.grazed&&near<.9f){s.grazed=true;score+=75;dashCooldown=Mathf.Max(0,dashCooldown-.35f);comboTimer=3.2f;}if(s.t.position.x<ScreenLeft-.35f||s.t.position.x>ScreenRight+.35f||s.t.position.y<BottomEdge-.35f||s.t.position.y>TopEdge+.35f)DestroyShot(i);}}
        }
    }
    void DestroyShot(int i){if(shots[i].t)Destroy(shots[i].t.gameObject);shots.RemoveAt(i);}
    void DropPickup(Vector3 at)
    {PickupKind kind=Random.value<.63f?PickupKind.Weapon:Random.value<.62f?PickupKind.Repair:PickupKind.Nova;var o=SpriteObj(kind==PickupKind.Weapon?"Weapon cell":kind==PickupKind.Repair?"Hull cell":"Nova charge",crystalSprite,at,10,new Vector3(.8f,.8f,1));o.GetComponent<SpriteRenderer>().color=kind==PickupKind.Weapon?gold:kind==PickupKind.Repair?cyan:new Color(1f,.53f,.8f);drops.Add(new Drop{t=o.transform,kind=kind});}
    void UpdateDrops(float dt)
    {for(int i=drops.Count-1;i>=0;i--){var d=drops[i];if(!d.t){drops.RemoveAt(i);continue;}d.age+=dt;d.t.position+=new Vector3(-2.4f,Mathf.Sin(d.age*3)*.8f,0)*dt;d.t.Rotate(0,0,90*dt);if(Vector2.Distance(d.t.position,ship.position)<.7f){PlaySfx(3);if(d.kind==PickupKind.Weapon){weaponLevel=Mathf.Min(3,weaponLevel+1);Announce("WEAPON OVERDRIVE",1.1f);score+=250;}else if(d.kind==PickupKind.Repair){lives=Mathf.Min(5,lives+1);Announce("HULL REPAIRED",1.1f);score+=200;}else {for(int j=foes.Count-1;j>=0;j--)RemoveFoe(j,false);foreach(var s in shots)if(!s.friendly&&s.t)Destroy(s.t.gameObject);Announce("NOVA BURST",1.1f);score+=300;}Destroy(d.t.gameObject);drops.RemoveAt(i);}else if(d.t.position.x<-6){Destroy(d.t.gameObject);drops.RemoveAt(i);}}}
    void HitPlayer()
    {if(invincible>0||gameOver)return;lives--;combo=0;comboTimer=0;invincible=1.25f;shake=.32f;PlaySfx(2);Burst(ship.position,coral,18);for(int i=shots.Count-1;i>=0;i--)if(!shots[i].friendly)DestroyShot(i);if(lives<=0)ShowResults(false);}
    void Burst(Vector3 at,Color color,int count)
    {for(int i=0;i<count;i++){float a=Random.value*Mathf.PI*2,s=Random.Range(1.2f,5.5f),life=Random.Range(.2f,.55f);var o=SpriteObj("Spark",shotSprite,at,15,Vector3.one*Random.Range(.12f,.28f));o.GetComponent<SpriteRenderer>().color=color;StartCoroutine(Spark(o.transform,new Vector2(Mathf.Cos(a)*s,Mathf.Sin(a)*s),life));}}
    System.Collections.IEnumerator Spark(Transform t,Vector2 v,float life)
    {float left=life;while(left>0&&t){float dt=Time.deltaTime;left-=dt;t.position+=new Vector3(v.x,v.y,0)*dt;v*=.94f;t.localScale*=.96f;yield return null;}if(t)Destroy(t.gameObject);}
    void UpdateBoss(float dt)
    {
        if(!bossActive&&!bossDefeated&&elapsed>30){bossActive=true;bossHp=bossMaxHp;for(int i=foes.Count-1;i>=0;i--){if(foes[i].t)Destroy(foes[i].t.gameObject);foes.RemoveAt(i);}for(int i=shots.Count-1;i>=0;i--)DestroyShot(i);for(int i=drops.Count-1;i>=0;i--){if(drops[i].t)Destroy(drops[i].t.gameObject);drops.RemoveAt(i);}for(int i=hazards.Count-1;i>=0;i--){if(hazards[i].t)Destroy(hazards[i].t.gameObject);hazards.RemoveAt(i);}var o=SpriteObj("BOSS - ECLIPSE MANTA",bossSprite,new Vector3(11.5f,0,0),12,new Vector3(1.6f,1.6f,1));boss=o.transform;bossRenderer=o.GetComponent<SpriteRenderer>();bossMoveTimer=0;bossFireTimer=.9f;PlaySfx(4);Announce("WARNING: ECLIPSE MANTA",2.3f);bossTitle.gameObject.SetActive(true);bossBack.gameObject.SetActive(true);bossFill.gameObject.SetActive(true);}
        if(!bossActive||!boss)return;bossMoveTimer+=dt;float targetX=bossMoveTimer<2.4f?Mathf.Lerp(11.5f,5.7f,Mathf.Clamp01(bossMoveTimer/2.4f)):5.7f;float targetY=Mathf.Sin(bossMoveTimer*(bossHp<bossMaxHp*.5f?1.6f:1.05f))*1.8f;boss.position=Vector3.Lerp(boss.position,new Vector3(targetX,targetY,0),1-Mathf.Exp(-3*dt));bossRenderer.color=bossHp<bossMaxHp*.5f&&Mathf.Sin(Time.time*18)>0?new Color(1,.68f,.82f):Color.white;
        bossFireTimer-=dt;if(bossFireTimer<=0){Vector2 aim=((Vector2)ship.position-(Vector2)boss.position).normalized;int n=bossHp<bossMaxHp*.5f?7:5;float spread=bossHp<bossMaxHp*.5f?.68f:.45f;for(int i=0;i<n;i++){float ang=(-spread+(2*spread*i/(n-1)));Vector2 dir=new Vector2(aim.x*Mathf.Cos(ang)-aim.y*Mathf.Sin(ang),aim.x*Mathf.Sin(ang)+aim.y*Mathf.Cos(ang));HostileShot(boss.position+Vector3.left*.7f,dir,bossHp<bossMaxHp*.5f?6.5f:5.1f);}bossFireTimer=bossHp<bossMaxHp*.5f?.72f:1.08f;}
        float pct=Mathf.Clamp01(bossHp/bossMaxHp);bossFill.rectTransform.sizeDelta=new Vector2(440*pct,8);if(calloutTimer<=0)calloutText.text="";
    }
    void DefeatBoss()
    {if(!bossActive)return;bossActive=false;bossDefeated=true;PlaySfx(5,1.5f);if(boss){Burst(boss.position,gold,50);Destroy(boss.gameObject);}boss=null;score+=5000+combo*100;combo=Mathf.Min(9,combo+3);bossTitle.text="SECTOR CLEARED";bossTitle.color=gold;bossFill.gameObject.SetActive(false);bossBack.gameObject.SetActive(false);Announce("ECLIPSE MANTA DOWN!",4);StartCoroutine(VictoryAfter(4.2f));}
    System.Collections.IEnumerator VictoryAfter(float delay){yield return new WaitForSeconds(delay);if(gameOver)yield break;ShowResults(true);}
    void BeginRun()
    {
        foreach(var f in foes)if(f.t)Destroy(f.t.gameObject);foes.Clear();
        foreach(var s in shots)if(s.t)Destroy(s.t.gameObject);shots.Clear();
        foreach(var d in drops)if(d.t)Destroy(d.t.gameObject);drops.Clear();
        foreach(var h in hazards)if(h.t)Destroy(h.t.gameObject);hazards.Clear();
        if(boss)Destroy(boss.gameObject);boss=null;
        elapsed=0;spawnTimer=.75f;hazardTimer=1.35f;fireTimer=0;dashCooldown=0;dashDuration=0;invincible=0;comboTimer=0;bossFireTimer=0;bossMoveTimer=0;shake=0;scrollSpeed=0;
        score=0;lives=3;weaponLevel=1;combo=0;bestCombo=0;kills=0;lastMoveDirection=Vector2.right;dashDirection=Vector2.right;bossHp=bossMaxHp;bossActive=false;bossDefeated=false;gameOver=false;inLobby=false;wonRun=false;ship.position=new Vector3(ShipStartX,0,0);shipRenderer.color=Color.white;cameraRig.position=cameraHome;
        lobbyRoot.gameObject.SetActive(false);resultRoot.gameObject.SetActive(false);gameHudRoot.gameObject.SetActive(true);bossTitle.gameObject.SetActive(false);bossBack.gameObject.SetActive(false);bossFill.gameObject.SetActive(false);SetMusic(flightMusic);Announce("BOOST ENGAGED",.8f);
    }
    void UpdateStatus(float dt)
    {if(!bossActive&&!bossDefeated&&elapsed>18&&Mathf.FloorToInt(elapsed)%12==0&&calloutTimer<=0)Announce("CONTACTS INBOUND",.8f);scoreText.text="SCORE  "+score.ToString("000000")+"     x"+Mathf.Max(1,Mathf.Min(5,1+combo/2));statusText.text="HULL  "+new string('|',Mathf.Max(0,lives))+"   GUN "+new string('I',weaponLevel)+"   SPEED "+scrollSpeed.ToString("0");if(calloutTimer<=0&&!bossDefeated)calloutText.text="";dashFill.rectTransform.sizeDelta=new Vector2(130*(1-Mathf.Clamp01(dashCooldown/2.1f)),5);if(shake>0){shake=Mathf.Max(0,shake-dt);cameraRig.position=cameraHome+(Vector3)(Random.insideUnitCircle*shake);}else cameraRig.position=cameraHome;}
}
