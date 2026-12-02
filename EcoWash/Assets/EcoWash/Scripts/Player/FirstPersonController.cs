using UnityEngine;

namespace EcoWash
{
    /// <summary>
    /// The technician: first-person walking, sprinting, jumping and ladder climbing.
    /// WASD move · mouse look · Shift sprint · Space jump · W toward a ladder to climb it.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class FirstPersonController : MonoBehaviour
    {
        public Camera cam;
        public float eyeHeight = 1.65f;
        public float walkSpeed = 4.2f;
        public float sprintSpeed = 7f;
        public float climbSpeed = 2.8f;
        public float jumpSpeed = 5.2f;
        public float gravity = -20f;
        public float lookSensitivity = 2.2f;
        public bool inputEnabled;

        [Header("Automated testing")]
        public bool simulateInput;
        public Vector2 simMove;
        public bool simJump;

        public float Speed01 { get; private set; }
        public bool Climbing { get; private set; }
        public bool NearLadder { get; private set; }
        public bool Grounded => _cc != null && _cc.isGrounded;
        public Vector2 LookDelta { get; private set; }

        CharacterController _cc;
        float _pitch, _bobT;
        Vector3 _velocity, _lastSafe, _exitVel;
        float _exitTimer;
        readonly Collider[] _hits = new Collider[8];
        const int LadderMask = 1 << 2; // scaffold triggers live on the Ignore Raycast layer

        void Awake()
        {
            _cc = GetComponent<CharacterController>();
        }

        public void Teleport(Vector3 feet, float yaw)
        {
            _cc.enabled = false;
            transform.SetPositionAndRotation(feet, Quaternion.Euler(0f, yaw, 0f));
            _pitch = 0f;
            if (cam != null) cam.transform.localRotation = Quaternion.identity;
            _velocity = Vector3.zero;
            Climbing = false;
            _cc.enabled = true;
            _lastSafe = feet;
        }

        public void LookAt(Vector3 point)
        {
            Vector3 d = point - (transform.position + Vector3.up * eyeHeight);
            transform.rotation = Quaternion.Euler(0f, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 0f);
            _pitch = Mathf.Clamp(-Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, -80f, 80f);
            if (cam != null) cam.transform.localEulerAngles = new Vector3(_pitch, 0f, 0f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || !_cc.enabled) return;

            Vector2 move = Vector2.zero;
            bool jump = false, sprint = false;
            LookDelta = Vector2.zero;
            if (simulateInput)
            {
                move = simMove;
                jump = simJump;
                simJump = false;
            }
            else if (inputEnabled && Cursor.lockState == CursorLockMode.Locked)
            {
                float mx = Input.GetAxis("Mouse X") * lookSensitivity;
                float my = Input.GetAxis("Mouse Y") * lookSensitivity;
                LookDelta = new Vector2(mx, my);
                transform.Rotate(0f, mx, 0f);
                _pitch = Mathf.Clamp(_pitch - my, -85f, 85f);
                cam.transform.localEulerAngles = new Vector3(_pitch, 0f, 0f);
                move = new Vector2((Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
                                   (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
                jump = Input.GetKeyDown(KeyCode.Space);
                sprint = Input.GetKey(KeyCode.LeftShift);
            }
            if (move.sqrMagnitude > 1f) move.Normalize();

            var ladder = FindLadder();
            NearLadder = ladder != null;
            if (!Climbing && ladder != null && _exitTimer <= 0f &&
                Vector3.Dot(transform.forward, -ladder.toClimber) > 0.25f &&
                ((move.y > 0.1f && transform.position.y < ladder.topY - 0.3f) ||
                 (move.y < -0.1f && transform.position.y > ladder.bottomY + 0.5f)))
                Climbing = true;
            if (Climbing && ladder == null) Climbing = false;

            if (Climbing) Climb(ladder, move, jump, dt);
            else Walk(move, jump, sprint, dt);

            // head bob
            if (cam != null)
            {
                _bobT += dt * Mathf.Lerp(0f, 11f, Speed01);
                float bob = Mathf.Sin(_bobT) * 0.035f * Speed01;
                cam.transform.localPosition = new Vector3(0f, eyeHeight + bob, 0f);
            }

            if (_cc.isGrounded && !Climbing) _lastSafe = transform.position;
            if (transform.position.y < -8f) Teleport(_lastSafe + Vector3.up * 0.2f, transform.eulerAngles.y);
        }

        void Walk(Vector2 move, bool jump, bool sprint, float dt)
        {
            Vector3 wish = (transform.right * move.x + transform.forward * move.y) * (sprint ? sprintSpeed : walkSpeed);
            if (_exitTimer > 0f)
            {
                _exitTimer -= dt;      // stepping off the top of a ladder onto the deck
                wish = _exitVel;
            }
            if (_cc.isGrounded)
            {
                if (_velocity.y < 0f) _velocity.y = -2f;
                if (jump) _velocity.y = jumpSpeed;
            }
            _velocity.y += gravity * dt;
            _cc.Move((wish + Vector3.up * _velocity.y) * dt);
            Speed01 = _cc.isGrounded ? Mathf.Clamp01(wish.magnitude / sprintSpeed) : 0f;
        }

        void Climb(Ladder ladder, Vector2 move, bool jump, float dt)
        {
            _velocity = Vector3.zero;
            Speed01 = Mathf.Abs(move.y) * 0.5f;
            Vector3 m = Vector3.up * (move.y * climbSpeed);
            float feet = transform.position.y;
            if (move.y > 0.1f && feet > ladder.topY - 0.25f)
            {
                // at the top: rise just clear of the deck, then step off onto it
                if (feet < ladder.topY + 0.08f) m = Vector3.up * climbSpeed;
                else
                {
                    Climbing = false;
                    _exitVel = ladder.exitDir * 2.6f;
                    _exitTimer = 0.45f;
                    _velocity = Vector3.zero;
                    return;
                }
            }
            else
            {
                // stay snug against the ladder line
                Vector3 toLine = ladder.linePoint - transform.position;
                toLine.y = 0f;
                m += toLine * 4f;
            }
            if (jump)
            {
                Climbing = false;
                _velocity = ladder.toClimber * 3f + Vector3.up * 2f;
                return;
            }
            if (move.y < -0.1f && _cc.isGrounded) Climbing = false;
            _cc.Move(m * dt);
        }

        Ladder FindLadder()
        {
            Vector3 p0 = transform.position + Vector3.up * (_cc.radius + 0.05f);
            Vector3 p1 = transform.position + Vector3.up * (_cc.height - _cc.radius);
            int n = Physics.OverlapCapsuleNonAlloc(p0, p1, _cc.radius + 0.1f, _hits, LadderMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var l = _hits[i].GetComponent<Ladder>();
                if (l != null) return l;
            }
            return null;
        }
    }
}
