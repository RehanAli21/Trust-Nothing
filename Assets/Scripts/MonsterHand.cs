using UnityEngine;

namespace TrustNothing
{
    /// <summary>
    /// Put on a monster arm's hitbox (added automatically by MonsterController from its
    /// Left/Right Hand fields). While overlapping the player it reports to the monster,
    /// which only acts on it during the attack's hit window.
    /// </summary>
    public class MonsterHand : MonoBehaviour
    {
        private MonsterController _monster;

        public void Init(MonsterController monster)
        {
            _monster = monster;
            var col = GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
        }

        private void OnTriggerStay(Collider other)
        {
            if (other.GetComponentInParent<ThirdPersonController>() == null) return;
            if (_monster != null) _monster.OnArmHit(gameObject.name);
        }
    }
}
